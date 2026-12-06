/**
 * PlateInstancedLayer.ts —— 万张钢板 GPU 实例化渲染器
 *
 * 【图形学原理：为什么必须用 InstancedMesh】
 * 普通做法是"一张钢板 = 一个 Mesh"，10000 张钢板 = 10000 次 DrawCall，
 * 每次 DrawCall 都要 CPU 提交一次绘制指令 + 切换一次 GPU 状态，帧率必然崩。
 * InstancedMesh 的思路等同于 C# 里的"批处理"：几何体与材质只上传一次，
 * 额外上传一个 instanceMatrix 数组（每张钢板一个 4x4 世界矩阵）和 instanceColor 数组，
 * GPU 在一次 DrawCall 里循环绘制全部实例 —— 10000 张钢板仍然只有 1 次 DrawCall。
 *
 * 【图形学原理：Matrix4.compose(position, quaternion, scale)】
 * 每张钢板的世界矩阵 = 平移 T * 旋转 R * 缩放 S。
 * 我们用单位立方体（1x1x1）做"模具"，靠 S 把模具拉伸成 12m x 0.02m x 2.8m 的钢板，
 * 再靠 T 把它放到垛位中心 (posX, visualPosY, posZ)。
 * 顺序不能反：先缩放再平移，否则平移量本身会被缩放。
 *
 * 【图形学原理：instanceColor 与"幽灵态"】
 * instanceColor 是逐实例的顶点色乘数。未命中筛选的钢板直接压暗为低饱和深灰蓝，
 * 属于"不透明 + 改色"方案，比"半透明"方案省掉一次按深度排序（透明排序是万级物体的性能杀手）。
 */

import * as THREE from 'three';
import type { PlateFilterCriteria, PlateRenderItemDto, PlateStatus } from '../types/yard';
import { computeVisualPosY, plateSizeMeters, type ThicknessScale } from './CoordTransform';

/** 五种钢板状态对应的工业高对比配色 */
export const PLATE_STATUS_COLORS: Readonly<Record<PlateStatus, number>> = {
  PendingInspect: 0xf59e0b, // 待检：琥珀金
  InStock: 0x38bdf8, // 在库合格：海蓝
  Pretreated: 0x10b981, // 已抛丸预处理：青绿
  ReservedWO: 0xf97316, // 工单锁定待出库：亮橙
  Remnant: 0xd946ef, // 余料板：紫红
};

/** 未命中筛选时的"幽灵态"颜色：低饱和深灰蓝 */
export const GHOST_PLATE_COLOR = 0x162032;

/** 单张钢板的实时视觉变换（拾取高亮框、相机聚焦都要用） */
export interface PlateVisualTransform {
  center: THREE.Vector3;
  size: THREE.Vector3;
}

/** 判断筛选条件是否为空（空条件 = 全彩显示） */
export function isFilterEmpty(filter: PlateFilterCriteria | null | undefined): boolean {
  if (!filter) return true;
  return !filter.shipNo && !filter.grade && !filter.status;
}

/** 判断钢板是否命中筛选条件（空字段视为"不限"） */
export function matchesPlateFilter(plate: PlateRenderItemDto, filter: PlateFilterCriteria): boolean {
  if (filter.shipNo && plate.shipNo !== filter.shipNo) return false;
  if (filter.grade && plate.grade !== filter.grade) return false;
  if (filter.status && plate.status !== filter.status) return false;
  return true;
}

export class PlateInstancedLayer {
  /** 挂载容器：内部只放一个 InstancedMesh；重建容量时替换子节点，外层无需关心 */
  readonly group: THREE.Group = new THREE.Group();

  private readonly geometry: THREE.BoxGeometry;

  private readonly material: THREE.MeshStandardMaterial;

  private mesh: THREE.InstancedMesh;

  private capacity: number;

  private plates: PlateRenderItemDto[] = [];

  /** plateId → instanceId，O(1) 双向映射的一半 */
  private readonly plateIdToInstanceId = new Map<string, number>();

  /** 每张钢板当前的视觉中心高度（随厚度比例重算） */
  private visualPosY: number[] = [];

  /** 每张钢板的原始状态色（筛选清空时用于恢复全彩） */
  private readonly baseColors: THREE.Color[] = [];

  private thicknessScale: ThicknessScale = 1;

  private matchedCount = -1;

  private readonly tempMatrix = new THREE.Matrix4();

  private readonly tempPosition = new THREE.Vector3();

  private readonly tempScale = new THREE.Vector3();

  /** 钢板朝向：长边沿 X（跨间方向），不旋转 */
  private readonly identityQuaternion = new THREE.Quaternion();

  private readonly whiteColor = new THREE.Color(0xffffff);

  private readonly ghostColor = new THREE.Color(GHOST_PLATE_COLOR);

  constructor(capacity = 12000) {
    this.capacity = Math.max(1, Math.floor(capacity));
    this.geometry = new THREE.BoxGeometry(1, 1, 1);
    this.material = new THREE.MeshStandardMaterial({
      color: 0xffffff,
      metalness: 0.55,
      roughness: 0.42,
    });
    this.mesh = this.allocate(this.capacity);
  }

  /** 钢板总数 */
  get totalCount(): number {
    return this.plates.length;
  }

  /** 可见钢板数：筛选生效时 = 命中张数，否则 = 全部 */
  get visibleCount(): number {
    return this.matchedCount >= 0 ? this.matchedCount : this.plates.length;
  }

  /** 当前厚度视觉比例 */
  get currentThicknessScale(): ThicknessScale {
    return this.thicknessScale;
  }

  /** 底层实例网格（射线拾取目标） */
  get instancedMesh(): THREE.InstancedMesh {
    return this.mesh;
  }

  /** 写入全部钢板：重建双向映射、实例矩阵与实例颜色 */
  setPlates(plates: PlateRenderItemDto[]): void {
    this.plates = [...plates];
    this.matchedCount = -1;

    if (this.plates.length > this.capacity) {
      this.capacity = Math.ceil(this.plates.length * 1.25);
      this.disposeMesh();
      this.mesh = this.allocate(this.capacity);
    }

    this.plateIdToInstanceId.clear();
    this.baseColors.length = 0;
    this.plates.forEach((plate, instanceId) => {
      this.plateIdToInstanceId.set(plate.plateId, instanceId);
      this.baseColors.push(new THREE.Color(PLATE_STATUS_COLORS[plate.status] ?? 0x94a3b8));
    });

    this.mesh.count = this.plates.length;
    this.recomputeVisualPosY();
    this.writeMatrices();
    // 无筛选：全部恢复原始状态色
    this.writeColors(
      this.plates.map(() => true),
      false,
    );
  }

  /**
   * 切换厚度视觉比例（1x 真实 / 3x 增强观察）。
   * 原理：厚度被放大后若沿用原 posY，同垛上层钢板会"陷进"下层钢板里（穿模），
   * 或者与下层脱开（悬空）。这里整体重算 visualPosY 并批量刷新 instanceMatrix。
   */
  setThicknessScale(scale: ThicknessScale): void {
    if (this.thicknessScale === scale) return;
    this.thicknessScale = scale;
    this.recomputeVisualPosY();
    this.writeMatrices();
  }

  /**
   * 应用高亮筛选：命中钢板保持鲜亮（略微提亮），未命中压暗为幽灵态。
   * @returns 命中张数
   */
  applyHighlightFilter(filter: PlateFilterCriteria): number {
    const empty = isFilterEmpty(filter);
    const flags = this.plates.map((plate) => (empty ? true : matchesPlateFilter(plate, filter)));
    const matched = flags.reduce((sum, hit) => sum + (hit ? 1 : 0), 0);
    this.matchedCount = empty ? -1 : matched;
    // 筛选生效：命中略微提亮；筛选清空：纯原色
    this.writeColors(flags, !empty);
    return matched;
  }

  /** instanceId → 钢板 DTO */
  getPlateByInstanceId(instanceId: number): PlateRenderItemDto | undefined {
    return this.plates[instanceId];
  }

  /** plateId → instanceId（未找到返回 -1） */
  getInstanceIdByPlateId(plateId: string): number {
    return this.plateIdToInstanceId.get(plateId) ?? -1;
  }

  /** 钢板当前视觉中心高度（米） */
  getVisualPosY(instanceId: number): number {
    const plate = this.plates[instanceId];
    if (!plate) return 0;
    return this.visualPosY[instanceId] ?? plate.posY;
  }

  /** 钢板当前视觉包围盒中心与尺寸（贴合实时厚度比例） */
  getVisualTransform(instanceId: number): PlateVisualTransform | null {
    const plate = this.plates[instanceId];
    if (!plate) return null;
    const size = plateSizeMeters(plate);
    return {
      center: new THREE.Vector3(plate.posX, this.getVisualPosY(instanceId), plate.posZ),
      // 厚度方向必须乘上当前视觉比例，否则 3x 模式下高亮框会比钢板实际渲染厚度薄
      size: new THREE.Vector3(size.lengthM, size.thicknessM * this.thicknessScale, size.widthM),
    };
  }

  /** 释放 GPU 资源 */
  dispose(): void {
    this.disposeMesh();
    this.geometry.dispose();
    this.material.dispose();
    this.group.clear();
    this.plates = [];
    this.plateIdToInstanceId.clear();
    this.baseColors.length = 0;
    this.visualPosY = [];
  }

  private allocate(capacity: number): THREE.InstancedMesh {
    const mesh = new THREE.InstancedMesh(this.geometry, this.material, capacity);
    mesh.name = 'PlateInstancedMesh';
    mesh.count = 0;
    // 钢板实例矩阵会随厚度比例整体刷新，声明为动态缓冲，避免每帧重传
    mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
    // 关闭视锥剔除：包围球随实例矩阵变化，剔除收益远小于误剔除风险
    mesh.frustumCulled = false;
    mesh.castShadow = false;
    mesh.receiveShadow = false;
    this.group.clear();
    this.group.add(mesh);
    return mesh;
  }

  private disposeMesh(): void {
    this.group.remove(this.mesh);
    this.mesh.dispose();
  }

  private recomputeVisualPosY(): void {
    const map = computeVisualPosY(this.plates, this.thicknessScale);
    this.visualPosY = this.plates.map((plate) => map.get(plate.plateId) ?? plate.posY);
  }

  /** 批量写入每张钢板的世界矩阵：M = T(pos) * R(identity) * S(长, 厚, 宽) */
  private writeMatrices(): void {
    this.plates.forEach((plate, instanceId) => {
      const size = plateSizeMeters(plate);
      this.tempPosition.set(plate.posX, this.visualPosY[instanceId] ?? plate.posY, plate.posZ);
      this.tempScale.set(size.lengthM, size.thicknessM * this.thicknessScale, size.widthM);
      this.tempMatrix.compose(this.tempPosition, this.identityQuaternion, this.tempScale);
      this.mesh.setMatrixAt(instanceId, this.tempMatrix);
    });
    this.mesh.instanceMatrix.needsUpdate = true;
    this.mesh.computeBoundingSphere();
    this.mesh.computeBoundingBox();
  }

  /** 批量写入实例颜色：命中可提亮、未命中幽灵态 */
  private writeColors(hitFlags: boolean[], brightenHits: boolean): void {
    this.plates.forEach((_plate, instanceId) => {
      const base = this.baseColors[instanceId];
      const hit = hitFlags[instanceId] === true;
      if (!base) return;
      if (hit) {
        // 略微提亮：向白色插值 15%，保证命中钢板在暗色堆场里更醒目
        const color = brightenHits ? base.clone().lerp(this.whiteColor, 0.15) : base;
        this.mesh.setColorAt(instanceId, color);
      } else {
        this.mesh.setColorAt(instanceId, this.ghostColor);
      }
    });
    if (this.mesh.instanceColor) {
      this.mesh.instanceColor.needsUpdate = true;
    }
  }
}