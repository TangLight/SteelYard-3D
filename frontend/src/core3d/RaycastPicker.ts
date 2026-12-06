/**
 * RaycastPicker.ts —— 射线拾取器（悬停 / 点击 / 测距取点）
 *
 * 【图形学原理：射线拾取（Raycasting）】
 * 鼠标位置 (px, py) 先换算成 NDC 归一化设备坐标（x、y ∈ [-1, 1]）：
 *   ndcX = (px - rect.left) / rect.width * 2 - 1
 *   ndcY = -((py - rect.top) / rect.height * 2 - 1)      ← Y 轴要取反，屏幕向下、世界向上
 * 然后从相机位置沿"屏幕该点对应的世界方向"射出一条射线，
 * 逐个与物体的包围体求交，取距离相机最近的交点 —— 命中的就是用户看到的最前面那个物体。
 * 对 InstancedMesh，Three.js 会额外返回 instanceId，据此 O(1) 反查钢板 DTO。
 *
 * 【图形学原理：点击与拖拽如何区分】
 * OrbitControls 用左键拖拽旋转视角。判断"有效点击"必须比较按下与抬起的屏幕位移：
 * 位移 < 5px 视为点击（手抖容差），否则视为拖拽，否则旋转视角时会误选钢板。
 */

import * as THREE from 'three';
import type { PileDto, PlateRenderItemDto, YardSceneCallbacks } from '../types/yard';
import type { BimYardStructure } from './BimYardStructure';
import { PILLOW_TOP_Y } from './CoordTransform';
import type { GisShipyardLayer } from './GisShipyardLayer';
import type { MeasureTool3D } from './MeasureTool3D';
import type { PlateInstancedLayer } from './PlateInstancedLayer';

/** 按下到抬起的最大位移（像素）：小于它才算点击 */
const CLICK_MAX_MOVE_PX = 5;

/** 悬停拾取节流间隔（毫秒）：避免每次 mousemove 都做一次射线求交 */
const HOVER_THROTTLE_MS = 40;

/** 地面/枕木交点允许吸附到最近堆位的最大距离（米） */
const PILE_GROUND_PICK_MARGIN_M = 0.75;

/** 拾取器依赖 */
export interface RaycastPickerDeps {
  scene: THREE.Scene;
  camera: THREE.Camera;
  domElement: HTMLElement;
  plateLayer: PlateInstancedLayer;
  gisLayer: GisShipyardLayer;
  structure: BimYardStructure;
  measureTool: MeasureTool3D;
  callbacks: YardSceneCallbacks;
}

export class RaycastPicker {
  /** 高亮线框的挂载点 */
  readonly group: THREE.Group = new THREE.Group();

  private readonly deps: RaycastPickerDeps;

  private readonly raycaster = new THREE.Raycaster();

  private readonly pointerNdc = new THREE.Vector2();

  /** 地面平面 Y=0：测距时若没点中任何实体，退化到与地面求交 */
  private readonly groundPlane = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);

  private readonly boxEdgesGeometry: THREE.EdgesGeometry;

  private readonly hoverMaterial: THREE.LineBasicMaterial;

  private readonly selectMaterial: THREE.LineBasicMaterial;

  private readonly hoverBox: THREE.LineSegments;

  private readonly selectBox: THREE.LineSegments;

  private hoveredInstanceId = -1;

  private selectedInstanceId = -1;

  private measureMode = false;

  private pilePickMode = false;

  private hoveredPileId: string | null = null;

  private lastHoverTime = 0;

  private downPosition: { x: number; y: number } | null = null;

  constructor(deps: RaycastPickerDeps) {
    this.deps = deps;
    this.group.name = 'RaycastPickerOverlay';

    // 单位立方体的 12 条棱：靠 scale 贴合任意钢板尺寸
    this.boxEdgesGeometry = new THREE.EdgesGeometry(new THREE.BoxGeometry(1, 1, 1));
    this.hoverMaterial = new THREE.LineBasicMaterial({ color: 0x67e8f9, transparent: true, opacity: 0.85 });
    this.selectMaterial = new THREE.LineBasicMaterial({ color: 0x22d3ee, transparent: true, opacity: 1 });

    this.hoverBox = new THREE.LineSegments(this.boxEdgesGeometry, this.hoverMaterial);
    this.hoverBox.name = 'PlateHoverBox';
    this.hoverBox.visible = false;
    this.hoverBox.renderOrder = 10;
    this.selectBox = new THREE.LineSegments(this.boxEdgesGeometry, this.selectMaterial);
    this.selectBox.name = 'PlateSelectBox';
    this.selectBox.visible = false;
    this.selectBox.renderOrder = 11;

    this.group.add(this.hoverBox, this.selectBox);
    deps.scene.add(this.group);

    const dom = deps.domElement;
    dom.addEventListener('pointerdown', this.handlePointerDown);
    dom.addEventListener('pointerup', this.handlePointerUp);
    dom.addEventListener('pointermove', this.handlePointerMove);
    dom.addEventListener('pointerleave', this.handlePointerLeave);
  }

  /** 当前选中钢板 */
  get selectedPlate(): PlateRenderItemDto | null {
    if (this.selectedInstanceId < 0) return null;
    return this.deps.plateLayer.getPlateByInstanceId(this.selectedInstanceId) ?? null;
  }

  /** 切换测距模式：开启后左键点击改为"取测量点" */
  setMeasureMode(enabled: boolean): void {
    this.measureMode = enabled;
    if (enabled) {
      this.setPilePickMode(false);
      this.clearHover();
    }
  }

  /** 切换目标堆位点选模式：开启后悬停显示绿色堆位框，点击只触发 onPilePicked */
  setPilePickMode(enabled: boolean): void {
    this.pilePickMode = enabled;
    if (enabled) {
      this.measureMode = false;
      this.clearHover();
      return;
    }
    this.clearPileHover();
  }

  /** 按 plateId 选中钢板（focusPlateById / 宿主 LOCATE_PLATE 用） */
  selectPlateById(plateId: string): boolean {
    const instanceId = this.deps.plateLayer.getInstanceIdByPlateId(plateId);
    if (instanceId < 0) return false;
    this.selectInstance(instanceId);
    return true;
  }

  /** 取消选中并回调 null */
  clearSelection(): void {
    if (this.selectedInstanceId < 0) return;
    this.selectedInstanceId = -1;
    this.selectBox.visible = false;
    this.deps.callbacks.onPlateSelected?.(null);
  }

  /**
   * 钢板列表整体刷新后，按业务 plateId 重新映射选中实例。
   * 命中时只移动高亮框、不重复触发回调；钢板已出库时回调 null 让界面收起详情。
   */
  reconcileSelection(plateId: string | null): void {
    this.clearHover();
    this.clearPileHover();

    if (!plateId) {
      this.selectedInstanceId = -1;
      this.selectBox.visible = false;
      return;
    }

    const instanceId = this.deps.plateLayer.getInstanceIdByPlateId(plateId);
    if (instanceId >= 0) {
      this.selectedInstanceId = instanceId;
      this.updateBox(this.selectBox, instanceId);
      return;
    }

    const hadSelection = this.selectedInstanceId >= 0;
    this.selectedInstanceId = -1;
    this.selectBox.visible = false;
    if (hadSelection) this.deps.callbacks.onPlateSelected?.(null);
  }

  /** 厚度比例切换后，重新贴合高亮框（钢板高度变了） */
  refreshHighlightBoxes(): void {
    this.updateBox(this.hoverBox, this.hoveredInstanceId);
    this.updateBox(this.selectBox, this.selectedInstanceId);
  }

  /** 每帧调用：选中框呼吸高亮 */
  update(elapsedSeconds: number): void {
    if (!this.selectBox.visible) return;
    // 透明度在 0.5 ~ 1.0 之间正弦起伏，形成"呼吸"提示
    this.selectMaterial.opacity = 0.5 + 0.5 * (0.5 + 0.5 * Math.sin(elapsedSeconds * 4));
  }

  /** 移除监听并释放资源 */
  dispose(): void {
    const dom = this.deps.domElement;
    dom.removeEventListener('pointerdown', this.handlePointerDown);
    dom.removeEventListener('pointerup', this.handlePointerUp);
    dom.removeEventListener('pointermove', this.handlePointerMove);
    dom.removeEventListener('pointerleave', this.handlePointerLeave);

    this.deps.scene.remove(this.group);
    this.deps.structure.hidePileHighlight();
    this.boxEdgesGeometry.dispose();
    this.hoverMaterial.dispose();
    this.selectMaterial.dispose();
    this.group.clear();
  }

  private readonly handlePointerDown = (event: PointerEvent): void => {
    if (event.button !== 0) return;
    this.downPosition = { x: event.clientX, y: event.clientY };
  };

  private readonly handlePointerUp = (event: PointerEvent): void => {
    if (event.button !== 0 || !this.downPosition) return;
    const moveX = event.clientX - this.downPosition.x;
    const moveY = event.clientY - this.downPosition.y;
    this.downPosition = null;
    // 位移过大 = 拖拽旋转视角，不算点击
    if (Math.hypot(moveX, moveY) >= CLICK_MAX_MOVE_PX) return;
    this.handleClick(event);
  };

  private readonly handlePointerMove = (event: PointerEvent): void => {
    const now = performance.now();
    if (now - this.lastHoverTime < HOVER_THROTTLE_MS) return;
    this.lastHoverTime = now;
    this.handleHover(event);
  };

  private readonly handlePointerLeave = (): void => {
    this.clearHover();
    this.clearPileHover();
  };

  private handleHover(event: PointerEvent): void {
    this.updateRay(event);

    if (this.pilePickMode) {
      const pile = this.pickPile();
      if (!pile) {
        this.clearPileHover();
        return;
      }
      if (this.hoveredPileId !== pile.pileId) {
        this.hoveredPileId = pile.pileId;
        this.deps.structure.showPileHighlight(pile);
      }
      return;
    }

    const hit = this.pickPlate();
    if (!hit) {
      this.clearHover();
      return;
    }
    this.hoveredInstanceId = hit.instanceId;
    this.updateBox(this.hoverBox, hit.instanceId);
    const plate = this.deps.plateLayer.getPlateByInstanceId(hit.instanceId);
    this.deps.callbacks.onPlateHovered?.(plate ?? null, { x: event.clientX, y: event.clientY });
  }

  private handleClick(event: PointerEvent): void {
    this.updateRay(event);

    if (this.pilePickMode) {
      const pile = this.pickPile();
      if (pile) this.deps.callbacks.onPilePicked?.(pile);
      return;
    }

    if (this.measureMode) {
      const point = this.pickSurfacePoint();
      if (point) {
        this.deps.measureTool.addPoint(point);
      }
      return;
    }

    const plateHit = this.pickPlate();
    if (plateHit) {
      this.selectInstance(plateHit.instanceId);
      return;
    }

    // 没点中钢板：尝试点中 GIS 分区（内部会触发 onZoneClicked）
    const zone = this.deps.gisLayer.pickZone(this.raycaster);
    if (zone) return;

    // 点中空地：取消选中
    this.clearSelection();
  }

  private selectInstance(instanceId: number): void {
    this.selectedInstanceId = instanceId;
    this.updateBox(this.selectBox, instanceId);
    const plate = this.deps.plateLayer.getPlateByInstanceId(instanceId);
    this.deps.callbacks.onPlateSelected?.(plate ?? null);
  }

  private clearHover(): void {
    if (this.hoveredInstanceId < 0 && !this.hoverBox.visible) return;
    this.hoveredInstanceId = -1;
    this.hoverBox.visible = false;
    this.deps.callbacks.onPlateHovered?.(null);
  }

  /** 堆位结构重建后清空悬停缓存，避免同一 pileId 因缓存命中而不显示选框 */
  clearPileHover(): void {
    this.hoveredPileId = null;
    this.deps.structure.hidePileHighlight();
  }

  /** 屏幕坐标 → NDC → 更新射线 */
  private updateRay(event: PointerEvent): void {
    const rect = this.deps.domElement.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) return;
    this.pointerNdc.set(
      ((event.clientX - rect.left) / rect.width) * 2 - 1,
      -(((event.clientY - rect.top) / rect.height) * 2 - 1),
    );
    this.raycaster.setFromCamera(this.pointerNdc, this.deps.camera);
  }

  /** 拾取钢板实例：返回命中的 instanceId */
  private pickPlate(): { instanceId: number } | null {
    const mesh = this.deps.plateLayer.instancedMesh;
    if (mesh.count <= 0) return null;
    const hits = this.raycaster.intersectObject(mesh, false);
    if (hits.length === 0) return null;
    const instanceId = hits[0].instanceId;
    if (instanceId === undefined) return null;
    return { instanceId };
  }

  /**
   * 拾取目标堆位：钢板实例优先使用真实表面交点；地面格子/枕木使用近地面交点；
   * 高处厂房或龙门吊挡住视线时不穿透拾取，避免把结构物误判为堆位。
   */
  private pickPile(): PileDto | null {
    const targets: THREE.Object3D[] = [
      this.deps.plateLayer.instancedMesh,
      ...this.deps.structure.getPickTargets(),
    ];
    const hits = this.raycaster.intersectObjects(targets, false);
    const hit = hits[0];

    if (hit) {
      const isPlate = hit.object === this.deps.plateLayer.instancedMesh;
      if (!isPlate && hit.point.y > PILLOW_TOP_Y + 0.05) return null;
      return this.deps.structure.findPileAt(
        hit.point.x,
        hit.point.z,
        isPlate ? Number.POSITIVE_INFINITY : PILE_GROUND_PICK_MARGIN_M,
      );
    }

    const groundPoint = new THREE.Vector3();
    const intersected = this.raycaster.ray.intersectPlane(this.groundPlane, groundPoint);
    if (!intersected) return null;
    return this.deps.structure.findPileAt(
      groundPoint.x,
      groundPoint.z,
      PILE_GROUND_PICK_MARGIN_M,
    );
  }

  /** 拾取任意表面上的点（钢板 / BIM 结构 / GIS 体块 / 地面兜底） */
  private pickSurfacePoint(): THREE.Vector3 | null {
    const targets: THREE.Object3D[] = [
      this.deps.plateLayer.instancedMesh,
      ...this.deps.structure.getPickTargets(),
      ...this.deps.gisLayer.getZonePickTargets(),
    ];
    const hits = this.raycaster.intersectObjects(targets, false);
    if (hits.length > 0) {
      return hits[0].point.clone();
    }
    const groundPoint = new THREE.Vector3();
    return this.raycaster.ray.intersectPlane(this.groundPlane, groundPoint);
  }

  /** 让线框贴合钢板的实时尺寸与实时高度 */
  private updateBox(box: THREE.LineSegments, instanceId: number): void {
    if (instanceId < 0) {
      box.visible = false;
      return;
    }
    const transform = this.deps.plateLayer.getVisualTransform(instanceId);
    if (!transform) {
      box.visible = false;
      return;
    }
    box.position.copy(transform.center);
    // 四周留 0.08m 余量，避免线框与钢板表面重合产生 Z-fighting；厚度方向至少 0.06m 保证可见
    box.scale.set(
      transform.size.x + 0.08,
      Math.max(transform.size.y, 0.06) + 0.06,
      transform.size.z + 0.08,
    );
    box.visible = true;
  }
}
