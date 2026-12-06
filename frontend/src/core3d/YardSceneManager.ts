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
  NavigationMode,
  PlateFilterCriteria,
  PlateRenderItemDto,
  ViewPreset,
  YardSceneCallbacks,
} from '../types/yard';
import { BimYardStructure } from './BimYardStructure';
import type { PlanarBounds } from './CoordTransform';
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

/** 键盘漫游：键码 → 水平移动方向（右, 前），WASD 与方向键等价 */
const MOVE_KEYS: Readonly<Record<string, readonly [number, number]>> = {
  KeyW: [0, 1],
  ArrowUp: [0, 1],
  KeyS: [0, -1],
  ArrowDown: [0, -1],
  KeyA: [-1, 0],
  ArrowLeft: [-1, 0],
  KeyD: [1, 0],
  ArrowRight: [1, 0],
};

/** 焦点落在可编辑控件里时不拦截按键，避免影响筛选输入 */
function isEditableElement(target: EventTarget | null): boolean {
  if (typeof HTMLElement === 'undefined' || !(target instanceof HTMLElement)) return false;
  const tag = target.tagName;
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable;
}

/** 真实跨间联合包围盒：按 originX/originZ + lengthX/widthZ 求并集 */
function computeBaysBounds(bays: BayDto[]): PlanarBounds | null {
  let minX = Number.POSITIVE_INFINITY;
  let maxX = Number.NEGATIVE_INFINITY;
  let minZ = Number.POSITIVE_INFINITY;
  let maxZ = Number.NEGATIVE_INFINITY;

  for (const bay of bays) {
    if (
      !Number.isFinite(bay.originX) ||
      !Number.isFinite(bay.originZ) ||
      !Number.isFinite(bay.lengthX) ||
      !Number.isFinite(bay.widthZ)
    ) {
      continue;
    }
    minX = Math.min(minX, bay.originX);
    maxX = Math.max(maxX, bay.originX + bay.lengthX);
    minZ = Math.min(minZ, bay.originZ);
    maxZ = Math.max(maxZ, bay.originZ + bay.widthZ);
  }

  if (!Number.isFinite(minX) || !Number.isFinite(minZ)) return null;
  return { minX, maxX, minZ, maxZ };
}

/** 两个平面包围盒取并集（任一为空时返回另一个） */
function unionBounds(a: PlanarBounds | null, b: PlanarBounds | null): PlanarBounds | null {
  if (!a) return b;
  if (!b) return a;
  return {
    minX: Math.min(a.minX, b.minX),
    maxX: Math.max(a.maxX, b.maxX),
    minZ: Math.min(a.minZ, b.minZ),
    maxZ: Math.max(a.maxZ, b.maxZ),
  };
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

  /** 主平行光：自适应真实堆场时需要重设目标点与阴影视锥 */
  private mainLight!: THREE.DirectionalLight;

  /** 真实跨间的联合包围盒（loadBays 时更新） */
  private baysBounds: PlanarBounds | null = null;

  /** 首次载入真实跨间后只自动取景一次 */
  private hasAutoFitted = false;

  /** 当前镜头交互模式 */
  private navigationMode: NavigationMode = 'orbit';

  /** 正在按住的漫游键 */
  private readonly pressedKeys = new Set<string>();

  private shiftDown = false;

  private lastFrameMs = 0;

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
    this.controls.enablePan = true;
    // 平移沿水平地面进行：超大堆场里贴着地面拖着走比沿屏幕平面平移更符合厂区直觉
    this.controls.screenSpacePanning = false;
    // 限制俯仰角，避免相机钻到地面以下
    this.controls.maxPolarAngle = Math.PI * 0.495;
    // 用户一旦开始拖拽，立即交还控制权（打断正在进行的飞跃动画）
    this.controls.addEventListener('start', this.handleControlsStart);
    this.applyMouseMapping();

    window.addEventListener('keydown', this.handleKeyDown);
    window.addEventListener('keyup', this.handleKeyUp);
    window.addEventListener('blur', this.handleWindowBlur);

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

    // 真实堆场范围可能远超 GIS 演示范围：同步地面并让相机/雾/阴影随跨度自适应
    this.baysBounds = computeBaysBounds(bays);
    if (this.baysBounds) {
      this.gisLayer.syncBounds(this.baysBounds);
    }
    this.applySceneAdaptation();

    // 首次载入非空跨间时自动飞向基于真实联合包围盒的视角，避免初始镜头停在旧中心
    if (!this.hasAutoFitted && this.baysBounds) {
      this.hasAutoFitted = true;
      this.startFly(this.resolvePreset('yard_interior'));
    }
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

  /** 切换镜头交互模式：orbit = 左键旋转/右键平移；pan = 左键平移/右键旋转 */
  setNavigationMode(mode: NavigationMode): void {
    this.navigationMode = mode;
    this.applyMouseMapping();
  }

  /** 一键适配全景：平滑飞向完整框住当前真实堆场的最佳视角 */
  fitAll(): void {
    this.startFly(this.resolvePreset('overview'));
  }

  /** 平滑飞向指定跨区（BAY）：按跨间长宽与龙门吊轨高自适应斜视距离 */
  focusBayById(bayId: string): void {
    const bay = this.structure.getBays().find((item) => item.bayId === bayId);
    if (!bay) return;

    const bounds: PlanarBounds = {
      minX: bay.originX,
      maxX: bay.originX + bay.lengthX,
      minZ: bay.originZ,
      maxZ: bay.originZ + bay.widthZ,
    };
    const centerX = (bounds.minX + bounds.maxX) / 2;
    const centerZ = (bounds.minZ + bounds.maxZ) / 2;
    const railHeight = Number.isFinite(bay.craneRailHeightY) ? bay.craneRailHeightY : 0;

    // 斜视方向取西南偏高：既保留跨间纵深，又能让垛位与龙门吊同时入画
    const direction = new THREE.Vector3(-0.35, 0.55, 0.75).normalize();
    // 观察距离取 完整框住跨间平面所需距离 与 轨高 2.4 倍 的较大者，
    // 原理同 computeFitDistance：把跨间当作包围球，相机距离不足就会看到跨外的空白或钻进龙门吊结构里
    const distance = Math.max(45, this.computeFitDistance(bounds), railHeight * 2.4);
    this.startFly({
      position: new THREE.Vector3(
        centerX + direction.x * distance,
        direction.y * distance,
        centerZ + direction.z * distance,
      ),
      target: new THREE.Vector3(centerX, railHeight * 0.25, centerZ),
    });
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
    window.removeEventListener('keydown', this.handleKeyDown);
    window.removeEventListener('keyup', this.handleKeyUp);
    window.removeEventListener('blur', this.handleWindowBlur);
    this.pressedKeys.clear();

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
    this.mainLight = mainLight;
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

  /** 按当前模式重映射鼠标按键 */
  private applyMouseMapping(): void {
    if (this.navigationMode === 'pan') {
      this.controls.mouseButtons = {
        LEFT: THREE.MOUSE.PAN,
        MIDDLE: THREE.MOUSE.DOLLY,
        RIGHT: THREE.MOUSE.ROTATE,
      };
      return;
    }
    this.controls.mouseButtons = {
      LEFT: THREE.MOUSE.ROTATE,
      MIDDLE: THREE.MOUSE.DOLLY,
      RIGHT: THREE.MOUSE.PAN,
    };
  }

  private readonly handleKeyDown = (event: KeyboardEvent): void => {
    if (this.disposed || isEditableElement(event.target)) return;
    if (event.code === 'ShiftLeft' || event.code === 'ShiftRight') {
      this.shiftDown = true;
      return;
    }
    if (!(event.code in MOVE_KEYS)) return;
    this.pressedKeys.add(event.code);
    // 键盘接管视角：取消进行中的飞跃
    this.flyFrom = null;
    this.flyTo = null;
    // 方向键默认会滚动页面，这里拦掉
    if (event.code.startsWith('Arrow')) event.preventDefault();
  };

  private readonly handleKeyUp = (event: KeyboardEvent): void => {
    if (event.code === 'ShiftLeft' || event.code === 'ShiftRight') {
      this.shiftDown = false;
      return;
    }
    this.pressedKeys.delete(event.code);
  };

  private readonly handleWindowBlur = (): void => {
    this.pressedKeys.clear();
    this.shiftDown = false;
  };

  /**
   * 键盘自由漫游：沿相机当前水平前/后/左/右方向平移。
   * 原理：把“相机到目标点”的方向投影到水平面（去掉 Y 分量）得到前进轴，
   * 再用叉乘 forward x up 得到右手系右方向；相机与 target 同步平移，朝向保持不变。
   */
  private applyKeyboardRoam(dtSeconds: number): void {
    if (this.pressedKeys.size === 0 || dtSeconds <= 0) return;

    let right = 0;
    let forward = 0;
    for (const code of this.pressedKeys) {
      const direction = MOVE_KEYS[code];
      if (!direction) continue;
      right += direction[0];
      forward += direction[1];
    }
    if (right === 0 && forward === 0) return;

    const forwardAxis = new THREE.Vector3().subVectors(this.controls.target, this.camera.position);
    forwardAxis.y = 0;
    if (forwardAxis.lengthSq() < 1e-6) {
      this.camera.getWorldDirection(forwardAxis);
      forwardAxis.y = 0;
    }
    if (forwardAxis.lengthSq() < 1e-6) return;
    forwardAxis.normalize();
    const rightAxis = new THREE.Vector3(-forwardAxis.z, 0, forwardAxis.x);

    // 速度随观察距离缩放：俯瞰整个堆场时走得快，贴近钢板时走得慢；Shift 加速
    const distance = this.camera.position.distanceTo(this.controls.target);
    const speed = Math.max(30, distance * 0.9) * (this.shiftDown ? 3 : 1);

    const move = new THREE.Vector3()
      .addScaledVector(forwardAxis, forward)
      .addScaledVector(rightAxis, right);
    if (move.lengthSq() < 1e-9) return;
    move.normalize().multiplyScalar(speed * dtSeconds);

    this.camera.position.add(move);
    this.controls.target.add(move);
  }

  /**
   * 让相机、雾、控制器与主平行光随真实堆场跨度自适应。
   * 原理：远裁剪面、雾、阴影范围都与场景包围盒跨度成正比，
   * 否则超长堆场会被远裁剪面截断、被雾吞没，或落在阴影贴图范围之外变成“无影”。
   */
  private applySceneAdaptation(): void {
    const bounds = unionBounds(this.gisLayer.getContentBounds(), this.baysBounds);
    if (!bounds) return;

    const spanX = bounds.maxX - bounds.minX;
    const spanZ = bounds.maxZ - bounds.minZ;
    const maxSpan = Math.max(spanX, spanZ, 1);
    const centerX = (bounds.minX + bounds.maxX) / 2;
    const centerZ = (bounds.minZ + bounds.maxZ) / 2;

    this.camera.far = Math.max(4000, maxSpan * 8);
    this.camera.updateProjectionMatrix();

    const fog = this.scene.fog as THREE.Fog | null;
    if (fog) {
      fog.near = Math.max(480, maxSpan * 1.5);
      fog.far = Math.max(1650, maxSpan * 5);
    }

    const fitDistance = this.computeFitDistance(bounds);
    this.controls.maxDistance = Math.max(1200, maxSpan * 2.5, fitDistance * 1.15);

    const lightDirection = new THREE.Vector3(230, 195, 165).normalize();
    const lightDistance = Math.max(400, maxSpan * 1.2);
    this.mainLight.position.set(
      centerX + lightDirection.x * lightDistance,
      lightDirection.y * lightDistance,
      centerZ + lightDirection.z * lightDistance,
    );
    this.mainLight.target.position.set(centerX, 0, centerZ);
    this.mainLight.target.updateMatrixWorld();

    const shadowCamera = this.mainLight.shadow.camera;
    const half = Math.max(165, maxSpan * 0.75);
    shadowCamera.left = -half;
    shadowCamera.right = half;
    shadowCamera.top = half;
    shadowCamera.bottom = -half;
    shadowCamera.near = Math.max(30, lightDistance * 0.05);
    shadowCamera.far = lightDistance + maxSpan * 1.5;
    shadowCamera.updateProjectionMatrix();
  }

  /**
   * 完整框住包围盒所需的相机距离。
   * 原理：把包围盒当作半径 r 的包围球，透视相机在距离 d 处可见球半径为 d * sin(fov/2)，
   * 令其不小于 r 即 d = r / sin(fov/2)；取水平与垂直视场中较窄的一侧，两个方向都装得下。
   */
  private computeFitDistance(bounds: PlanarBounds): number {
    const radius = Math.hypot(bounds.maxX - bounds.minX, bounds.maxZ - bounds.minZ) / 2;
    const verticalFov = THREE.MathUtils.degToRad(this.camera.fov);
    const horizontalFov = 2 * Math.atan(Math.tan(verticalFov / 2) * this.camera.aspect);
    const halfAngle = Math.max(0.05, Math.min(verticalFov, horizontalFov) / 2);
    return Math.max(60, radius / Math.sin(halfAngle));
  }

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

    const dtSeconds = this.lastFrameMs > 0 ? Math.min(0.1, (timeMs - this.lastFrameMs) / 1000) : 0;
    this.lastFrameMs = timeMs;

    this.applyKeyboardRoam(dtSeconds);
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
    const yardBounds = this.gisLayer.findZoneByCategory('steel_yard')?.bounds ?? null;
    const contentBounds = this.gisLayer.getContentBounds();
    const fallback: PlanarBounds = { minX: 0, maxX: 240, minZ: 0, maxZ: 80 };
    // 真实跨间与 GIS 分区取并集：预设视角必须完整框住整个真实堆场
    const overviewBounds = unionBounds(contentBounds, this.baysBounds) ?? fallback;
    const interiorBounds = unionBounds(yardBounds, this.baysBounds) ?? fallback;

    const bays = this.structure.getBays();
    const cranes = this.structure.getCranes();

    switch (preset) {
      case 'overview': {
        const centerX = (overviewBounds.minX + overviewBounds.maxX) / 2;
        const centerZ = (overviewBounds.minZ + overviewBounds.maxZ) / 2;
        const distance = this.computeFitDistance(overviewBounds);
        const direction = new THREE.Vector3(-0.45, 0.75, 0.9).normalize();
        return {
          position: new THREE.Vector3(
            centerX + direction.x * distance,
            direction.y * distance,
            centerZ + direction.z * distance,
          ),
          target: new THREE.Vector3(centerX, 0, centerZ),
        };
      }
      case 'yard_interior': {
        const centerX = (interiorBounds.minX + interiorBounds.maxX) / 2;
        const centerZ = (interiorBounds.minZ + interiorBounds.maxZ) / 2;
        const distance = this.computeFitDistance(interiorBounds);
        const direction = new THREE.Vector3(-0.3, 0.35, 0.5).normalize();
        return {
          position: new THREE.Vector3(
            centerX + direction.x * distance,
            direction.y * distance,
            centerZ + direction.z * distance,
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
