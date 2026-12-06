/**
 * YardSceneManager.ts —— 三维场景总控（实现 IYardSceneController 冻结接口）
 *
 * 【图形学原理：渲染一帧发生了什么】
 * 1. 相机矩阵：camera.position + controls.target 决定"眼睛在哪、看哪里"，
 *    OrbitControls 负责把鼠标拖拽换算成绕目标点的球坐标旋转（带阻尼 = 惯性衰减）。
 * 2. 视图矩阵 × 投影矩阵 × 模型矩阵 = MVP，把世界坐标变换到屏幕。
 *    PerspectiveCamera 用的是透视投影：远处的物体更小，符合人眼。
 * 3. 光照：环境光提供基础亮度，平行主光模拟太阳，冷暖补光让金属钢板有层次。
 * 4. 色调映射：ACES 把 HDR 的高光压缩到显示器能表现的范围，避免过曝成一片白。
 *
 * 【图形学原理：相机平滑飞跃 = 三次缓动插值】
 * 直接把相机"瞬移"到目标视角会丢失空间方位感。
 * 我们对 camera.position 与 controls.target 同时做插值：
 *   p(t) = from + (to - from) * ease(t)，ease 为三次缓入缓出（起步慢、中间快、收尾慢），
 *   这样相机轨迹是一条平滑曲线，且始终盯着目标点，不会出现"甩头"。
 */

import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import type {
  BayDto,
  EnginePerfStats,
  GisFeatureCollection,
  IYardSceneController,
  PlateFilterCriteria,
  PlateRenderItemDto,
  ViewPreset,
  YardSceneCallbacks,
} from '../types/yard';
import { BimYardStructure } from './BimYardStructure';
import { GisShipyardLayer } from './GisShipyardLayer';
import { MeasureTool3D } from './MeasureTool3D';
import { PlateInstancedLayer } from './PlateInstancedLayer';
import { RaycastPicker } from './RaycastPicker';

/** 相机飞跃时长（秒） */
const FLY_DURATION_SECONDS = 1.0;

/** 性能统计间隔（毫秒） */
const PERF_INTERVAL_MS = 500;

/** 相机位姿：眼睛位置 + 观察目标点 */
interface CameraPose {
  position: THREE.Vector3;
  target: THREE.Vector3;
}

/** 三次缓入缓出：t ∈ [0,1] → [0,1] */
function easeInOutCubic(t: number): number {
  return t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
}

export class YardSceneManager implements IYardSceneController {
  public readonly container: HTMLElement;

  public readonly callbacks?: YardSceneCallbacks;

  private readonly scene: THREE.Scene;

  private readonly camera: THREE.PerspectiveCamera;

  private readonly renderer: THREE.WebGLRenderer;

  private readonly controls: OrbitControls;

  private readonly gisLayer: GisShipyardLayer;

  private readonly structure: BimYardStructure;

  private readonly plateLayer: PlateInstancedLayer;

  private readonly measureTool: MeasureTool3D;

  private readonly picker: RaycastPicker;

  private readonly resizeObserver: ResizeObserver;

  private rafId = 0;

  private disposed = false;

  private envRenderTarget: THREE.WebGLRenderTarget | null = null;

  // —— 相机飞跃状态 ——
  private flyFrom: CameraPose | null = null;

  private flyTo: CameraPose | null = null;

  private flyStartMs = 0;

  // —— 性能统计状态 ——
  private perfLastMs = 0;

  private perfFrameCount = 0;

  constructor(container: HTMLElement, callbacks?: YardSceneCallbacks) {
    this.container = container;
    this.callbacks = callbacks;

    this.scene = new THREE.Scene();
    this.scene.background = new THREE.Color(0x091324);
    // 远处加一点雾，弱化地面网格的尽头，形成空气透视
    this.scene.fog = new THREE.Fog(0x091324, 480, 1650);

    const width = Math.max(1, container.clientWidth);
    const height = Math.max(1, container.clientHeight);
    this.camera = new THREE.PerspectiveCamera(45, width / height, 0.5, 3000);

    this.renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
    // 像素比上限 2：4K 屏上再翻倍只会让片元着色器压力陡增
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    this.renderer.setSize(width, height);
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.12;
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.domElement.style.display = 'block';
    container.appendChild(this.renderer.domElement);

    this.setupEnvironment();

    this.controls = new OrbitControls(this.camera, this.renderer.domElement);
    this.controls.enableDamping = true;
    this.controls.dampingFactor = 0.08;
    this.controls.minDistance = 2;
    this.controls.maxDistance = 1200;
    // 限制俯仰角，避免相机钻到地面以下
    this.controls.maxPolarAngle = Math.PI * 0.495;
    // 用户一旦开始拖拽，立即交还控制权（打断正在进行的飞跃动画）
    this.controls.addEventListener('start', this.handleControlsStart);

    this.setupLights();

    this.gisLayer = new GisShipyardLayer((zoneId, category) => {
      this.callbacks?.onZoneClicked?.(zoneId, category);
    });
    this.structure = new BimYardStructure();
    this.plateLayer = new PlateInstancedLayer();
    this.measureTool = new MeasureTool3D(this.callbacks ?? {});

    this.scene.add(this.gisLayer.group);
    this.scene.add(this.structure.group);
    this.scene.add(this.plateLayer.group);
    this.scene.add(this.measureTool.group);

    this.picker = new RaycastPicker({
      scene: this.scene,
      camera: this.camera,
      domElement: this.renderer.domElement,
      plateLayer: this.plateLayer,
      gisLayer: this.gisLayer,
      structure: this.structure,
      measureTool: this.measureTool,
      callbacks: this.callbacks ?? {},
    });

    // 自适应窗口：容器尺寸变化时同步相机宽高比与渲染缓冲
    this.resizeObserver = new ResizeObserver(() => this.handleResize());
    this.resizeObserver.observe(container);

    const initial = this.resolvePreset('overview');
    this.camera.position.copy(initial.position);
    this.controls.target.copy(initial.target);
    this.controls.update();

    this.perfLastMs = performance.now();
    this.rafId = requestAnimationFrame(this.frame);
  }

  /** 载入船厂 GIS 分区底图 */
  loadGisZones(geojson: GisFeatureCollection): void {
    this.gisLayer.loadZones(geojson);
  }

  /** 载入堆场跨间定义并生成 BIM 结构 */
  loadBays(bays: BayDto[]): void {
    this.structure.loadBays(bays);
    this.picker.clearPileHover();
  }

  /** 载入钢板渲染列表 */
  setPlates(plates: PlateRenderItemDto[]): void {
    // 静默同步不能丢失当前选中：先记住业务 plateId，重建实例映射后再恢复高亮框
    const selectedPlateId = this.picker.selectedPlate?.plateId ?? null;
    this.plateLayer.setPlates(plates);
    this.picker.reconcileSelection(selectedPlateId);
  }

  /** 应用高亮筛选，返回命中张数 */
  applyHighlightFilter(filter: PlateFilterCriteria): number {
    return this.plateLayer.applyHighlightFilter(filter);
  }

  /** 相机平滑推近到指定钢板并选中高亮 */
  focusPlateById(plateId: string): void {
    const instanceId = this.plateLayer.getInstanceIdByPlateId(plateId);
    if (instanceId < 0) return;
    this.picker.selectPlateById(plateId);

    const transform = this.plateLayer.getVisualTransform(instanceId);
    if (!transform) return;
    // 观察距离随钢板尺寸自适应：12m 长的板退到 20m 外才看得全
    const distance = Math.max(14, Math.max(transform.size.x, transform.size.z) * 1.7);
    const position = new THREE.Vector3(
      transform.center.x - distance * 0.55,
      transform.center.y + distance * 0.6,
      transform.center.z + distance * 0.75,
    );
    this.startFly({ position, target: transform.center.clone() });
  }

  /** 飞向 5 个内置视角预设之一 */
  flyToPreset(preset: ViewPreset): void {
    this.startFly(this.resolvePreset(preset));
  }

  /** 切换钢板厚度视觉比例（1x 真实 / 3x 增强观察） */
  setThicknessScale(scale: 1 | 3): void {
    this.plateLayer.setThicknessScale(scale);
    this.picker.refreshHighlightBoxes();
  }

  /** 开/关三维测距模式 */
  setMeasureMode(enabled: boolean): void {
    this.measureTool.setEnabled(enabled);
    this.picker.setMeasureMode(enabled);
  }

  /** 开/关目标堆位点选模式；与测距互斥，避免同一次左键点击产生两种业务动作 */
  setPilePickMode(enabled: boolean): void {
    if (enabled) {
      this.measureTool.setEnabled(false);
      this.picker.setMeasureMode(false);
    }
    this.picker.setPilePickMode(enabled);
  }

  /** 清空测量线与标签 */
  clearMeasurements(): void {
    this.measureTool.clear();
  }

  /** 彻底释放几何体、材质、纹理、监听器与渲染循环 */
  dispose(): void {
    if (this.disposed) return;
    this.disposed = true;

    cancelAnimationFrame(this.rafId);
    this.resizeObserver.disconnect();
    this.controls.removeEventListener('start', this.handleControlsStart);

    this.picker.dispose();
    this.measureTool.dispose();
    this.plateLayer.dispose();
    this.structure.dispose();
    this.gisLayer.dispose();
    this.controls.dispose();

    // 兜底：把场景里残留的几何/材质/纹理全部释放
    this.scene.traverse((object) => {
      const mesh = object as THREE.Mesh;
      mesh.geometry?.dispose?.();
      const materials = Array.isArray(mesh.material) ? mesh.material : mesh.material ? [mesh.material] : [];
      for (const material of materials) {
        const texture = (material as THREE.MeshBasicMaterial).map;
        texture?.dispose?.();
        material.dispose?.();
      }
    });
    this.scene.environment = null;
    this.envRenderTarget?.dispose();
    this.envRenderTarget = null;
    this.scene.clear();

    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  /**
   * 生成工业级 IBL（基于图像的光照）环境反射贴图：
   * PBR 金属材质（钢板、龙门吊、江面）必须有 scene.environment 才能反射出真实的金属高光与层次，
   * 否则背光面会反射纯黑，看起来像暗淡发脏的塑料。
   */
  private setupEnvironment(): void {
    const pmremGenerator = new THREE.PMREMGenerator(this.renderer);
    pmremGenerator.compileEquirectangularShader();
    const roomEnv = new RoomEnvironment();
    this.envRenderTarget = pmremGenerator.fromScene(roomEnv, 0.04);
    this.scene.environment = this.envRenderTarget.texture;
    this.scene.environmentIntensity = 0.65;
    roomEnv.dispose();
    pmremGenerator.dispose();
  }

  private setupLights(): void {
    // 半球天光：模拟天空冷蓝漫反射与工业混凝土地面回光
    this.scene.add(new THREE.HemisphereLight(0xdbeafe, 0x1e293b, 0.78));

    // 平行主光：模拟斜阳从东南高空打向堆场，开启 2048 柔和阴影贴图塑造厂房与钢板垛落地厚重感
    const mainLight = new THREE.DirectionalLight(0xfff7ed, 2.2);
    mainLight.position.set(230, 195, 165);
    mainLight.target.position.set(120, 0, 42);
    mainLight.castShadow = true;
    mainLight.shadow.mapSize.set(2048, 2048);
    mainLight.shadow.camera.near = 30;
    mainLight.shadow.camera.far = 520;
    mainLight.shadow.camera.left = -165;
    mainLight.shadow.camera.right = 165;
    mainLight.shadow.camera.top = 120;
    mainLight.shadow.camera.bottom = -120;
    mainLight.shadow.bias = -0.0004;
    mainLight.shadow.normalBias = 0.025;
    this.scene.add(mainLight);
    this.scene.add(mainLight.target);

    // 西北侧冷青轮廓补光：勾勒钢板垛暗部棱角与龙门吊立体边缘
    const coolRim = new THREE.DirectionalLight(0x7dd3fc, 0.85);
    coolRim.position.set(-160, 115, -130);
    this.scene.add(coolRim);
  }

  private readonly handleControlsStart = (): void => {
    // 用户接管视角：取消进行中的飞跃
    this.flyFrom = null;
    this.flyTo = null;
  };

  private handleResize(): void {
    const width = Math.max(1, this.container.clientWidth);
    const height = Math.max(1, this.container.clientHeight);
    this.camera.aspect = width / height;
    this.camera.updateProjectionMatrix();
    this.renderer.setSize(width, height);
  }

  private readonly frame = (timeMs: number): void => {
    if (this.disposed) return;
    this.rafId = requestAnimationFrame(this.frame);

    this.updateFly(timeMs);
    this.controls.update();
    this.picker.update(timeMs / 1000);
    this.measureTool.update(timeMs / 1000);
    this.renderer.render(this.scene, this.camera);
    this.collectPerf(timeMs);
  };

  private startFly(pose: CameraPose): void {
    this.flyFrom = {
      position: this.camera.position.clone(),
      target: this.controls.target.clone(),
    };
    this.flyTo = pose;
    this.flyStartMs = performance.now();
  }

  private updateFly(timeMs: number): void {
    if (!this.flyFrom || !this.flyTo) return;
    const elapsed = (timeMs - this.flyStartMs) / 1000;
    const rawT = Math.min(1, Math.max(0, elapsed / FLY_DURATION_SECONDS));
    const eased = easeInOutCubic(rawT);

    this.camera.position.lerpVectors(this.flyFrom.position, this.flyTo.position, eased);
    this.controls.target.lerpVectors(this.flyFrom.target, this.flyTo.target, eased);

    if (rawT >= 1) {
      this.flyFrom = null;
      this.flyTo = null;
    }
  }

  /** 每 500ms 统计一次真实 FPS / DrawCalls / 三角形数 */
  private collectPerf(timeMs: number): void {
    this.perfFrameCount += 1;
    const elapsed = timeMs - this.perfLastMs;
    if (elapsed < PERF_INTERVAL_MS) return;

    const stats: EnginePerfStats = {
      fps: Math.round((this.perfFrameCount * 1000) / elapsed),
      drawCalls: this.renderer.info.render.calls,
      triangles: this.renderer.info.render.triangles,
      visiblePlates: this.plateLayer.visibleCount,
      totalPlates: this.plateLayer.totalCount,
    };
    this.perfFrameCount = 0;
    this.perfLastMs = timeMs;
    this.callbacks?.onPerfUpdate?.(stats);
  }

  /** 按已载入的 GIS / BIM 数据推导 5 个视角预设（无数据时回退到默认堆场范围） */
  private resolvePreset(preset: ViewPreset): CameraPose {
    const yardBounds = this.gisLayer.findZoneByCategory('steel_yard')?.bounds;
    const contentBounds = this.gisLayer.getContentBounds() ?? yardBounds;
    const fallback = { minX: 0, maxX: 240, minZ: 0, maxZ: 80 };
    const overviewBounds = contentBounds ?? fallback;
    const interiorBounds = yardBounds ?? fallback;

    const bays = this.structure.getBays();
    const cranes = this.structure.getCranes();

    switch (preset) {
      case 'overview': {
        const centerX = (overviewBounds.minX + overviewBounds.maxX) / 2;
        const centerZ = (overviewBounds.minZ + overviewBounds.maxZ) / 2;
        const size = Math.max(
          overviewBounds.maxX - overviewBounds.minX,
          overviewBounds.maxZ - overviewBounds.minZ,
        );
        return {
          position: new THREE.Vector3(centerX - size * 0.45, size * 0.75, centerZ + size * 0.9),
          target: new THREE.Vector3(centerX, 0, centerZ),
        };
      }
      case 'yard_interior': {
        const centerX = (interiorBounds.minX + interiorBounds.maxX) / 2;
        const centerZ = (interiorBounds.minZ + interiorBounds.maxZ) / 2;
        const lengthX = interiorBounds.maxX - interiorBounds.minX;
        return {
          position: new THREE.Vector3(
            centerX - lengthX * 0.3,
            lengthX * 0.35 + 20,
            centerZ + lengthX * 0.5,
          ),
          target: new THREE.Vector3(centerX, 2, centerZ),
        };
      }
      case 'bay_01': {
        const bay = bays[0];
        if (!bay) return this.resolvePreset('yard_interior');
        const centerZ = bay.originZ + bay.widthZ / 2;
        const restX = Number.isFinite(bay.craneRestX)
          ? bay.craneRestX
          : bay.originX + bay.lengthX * 0.5;
        return {
          position: new THREE.Vector3(
            restX - Math.min(60, bay.lengthX * 0.3),
            bay.craneRailHeightY * 1.6,
            centerZ + Math.max(40, bay.craneSpanZ * 1.6),
          ),
          target: new THREE.Vector3(restX, bay.craneRailHeightY * 0.5, centerZ),
        };
      }
      case 'bay_02': {
        const bay = bays[1] ?? bays[0];
        if (!bay) return this.resolvePreset('yard_interior');
        const centerZ = bay.originZ + bay.widthZ / 2;
        // B 跨聚焦薄板与东端辊道区
        const targetX = bay.originX + bay.lengthX * 0.8;
        return {
          position: new THREE.Vector3(
            targetX - 45,
            bay.craneRailHeightY * 1.3,
            centerZ + Math.max(40, bay.craneSpanZ * 1.5),
          ),
          target: new THREE.Vector3(targetX, 1.5, centerZ),
        };
      }
      case 'crane_cab': {
        const crane = cranes[0];
        if (!crane) return this.resolvePreset('bay_01');
        return {
          position: crane.getCabWorldPosition(new THREE.Vector3()),
          target: crane.getLookTarget(new THREE.Vector3()),
        };
      }
      default:
        return this.resolvePreset('overview');
    }
  }
}
