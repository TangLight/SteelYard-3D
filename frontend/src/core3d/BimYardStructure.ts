/**
 * BimYardStructure.ts —— 堆场 BIM 厂房钢结构与电磁龙门吊模型（全部程序化生成）
 *
 * 【图形学原理：H 型钢立柱为什么用 ExtrudeGeometry】
 * H 型钢的截面是一个"工"字形二维轮廓，型钢长度方向是等截面的，
 * 所以只需把截面描成 THREE.Shape，再沿长度方向挤出（Extrude）即可得到一根立柱。
 * 同一截面几何体配合 InstancedMesh 复用，一跨几十根立柱只占 1 次 DrawCall。
 *
 * 【图形学原理：父子矩阵层级（大车 → 小车 → 吊具）】
 * Three.js 的每个 Object3D 都有 local matrix（相对父节点）与 matrixWorld（世界）。
 * 渲染时 matrixWorld = 父节点 matrixWorld × 本节点 local matrix。
 * 把小车挂在龙门吊大车下、吊具挂在小车下，就得到一条"骨骼链"：
 *   - 移动大车（改 gantry.position.x）→ 小车和吊具自动跟着走；
 *   - 移动小车（改 trolley.position.z）→ 吊具自动跟着走；
 *   - 升降吊具（改 spreader.position.y）→ 钢丝绳只需要跟着缩放。
 * 这正是 M2 运动仿真要用的标准三级层级。
 *
 * 【图形学原理：半透明采光顶棚为什么用线框】
 * 顶棚如果做成不透明面片，会把鸟瞰视角下的堆场全部挡住；
 * 做成"极低透明度面片 + 桁架线框"既保留了厂房轮廓，又不遮挡钢板。
 */

import * as THREE from 'three';
import type { BayDto, PileDto } from '../types/yard';

/** 立柱沿 X 方向的柱距（米） */
const COLUMN_SPACING_M = 12;

/** 吊车梁顶面（轨道面）以上的厂房净高（米） */
const ROOF_CLEARANCE_M = 4.2;

/** 吊具静止中心高度（米）：需高于 3x 增强比例下最厚的钢板垛顶，避免与垛位穿模 */
const SPREADER_REST_Y = 8;

/** 枕木高度（米）：与 CoordTransform.PILLOW_TOP_Y 保持一致 */
const PILLOW_HEIGHT_M = 0.12;

/** 龙门吊三级骨骼节点（M2 运动仿真直接驱动这三个 Group） */
export interface CraneRig {
  bayId: string;
  /** 一级：大车（沿 X 方向行走） */
  gantry: THREE.Group;
  /** 二级：小车（沿 Z 方向行走） */
  trolley: THREE.Group;
  /** 三级：吊具（沿 Y 方向升降） */
  spreader: THREE.Group;
  /** 司机室世界坐标（crane_cab 预设视角用） */
  getCabWorldPosition(target?: THREE.Vector3): THREE.Vector3;
  /** 司机室俯视观察点（吊具正下方地面附近） */
  getLookTarget(target?: THREE.Vector3): THREE.Vector3;
}

/** 堆位在 XZ 平面上的包围范围：点选堆位时先用它做 O(n) 精确命中，再退化为最近距离判断 */
interface PileFootprint {
  pile: PileDto;
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
  centerX: number;
  centerZ: number;
}

export class BimYardStructure {
  /** 本图层所有对象的挂载点 */
  readonly group: THREE.Group = new THREE.Group();

  /** 可被射线命中的实体表面（测距工具用） */
  private readonly pickTargets: THREE.Object3D[] = [];

  private readonly cranes: CraneRig[] = [];

  private bays: BayDto[] = [];

  /** pileId → 平面包围范围；每次 loadBays 都按当前数据库返回的任意跨间重新建立 */
  private readonly pileFootprints = new Map<string, PileFootprint>();

  /** 目标堆位绿色发光选框：单位立方体线框，靠 position + scale 贴合任意垛位 */
  private readonly pileHighlight: THREE.LineSegments;

  private readonly disposables: Array<{ dispose(): void }> = [];

  /** 构造函数创建的共享材质：跨多次 loadBays 复用，只在 dispose() 时释放 */
  private readonly sharedDisposables: Array<{ dispose(): void }> = [];

  // —— 共享材质：整个厂房复用同一批材质，减少 GPU 状态切换 ——
  private readonly steelMaterial: THREE.MeshStandardMaterial;

  private readonly darkSteelMaterial: THREE.MeshStandardMaterial;

  private readonly redSafetyMaterial: THREE.MeshStandardMaterial;

  private readonly yellowMaterial: THREE.MeshStandardMaterial;

  private readonly timberMaterial: THREE.MeshStandardMaterial;

  private readonly roofMaterial: THREE.MeshBasicMaterial;

  private readonly trussLineMaterial: THREE.LineBasicMaterial;

  private readonly gridLineMaterial: THREE.LineBasicMaterial;

  private readonly railLineMaterial: THREE.LineBasicMaterial;

  private readonly pileHighlightMaterial: THREE.LineBasicMaterial;

  constructor() {
    this.group.name = 'BimYardStructure';

    this.steelMaterial = this.trackShared(
      new THREE.MeshStandardMaterial({ color: 0x64748b, roughness: 0.55, metalness: 0.6 }),
    );
    this.darkSteelMaterial = this.trackShared(
      new THREE.MeshStandardMaterial({ color: 0x334155, roughness: 0.6, metalness: 0.55 }),
    );
    this.redSafetyMaterial = this.trackShared(
      new THREE.MeshStandardMaterial({ color: 0xef4444, roughness: 0.5, metalness: 0.3 }),
    );
    this.yellowMaterial = this.trackShared(
      new THREE.MeshStandardMaterial({ color: 0xfacc15, roughness: 0.45, metalness: 0.35 }),
    );
    this.timberMaterial = this.trackShared(
      new THREE.MeshStandardMaterial({ color: 0x78350f, roughness: 0.9, metalness: 0.05 }),
    );
    this.roofMaterial = this.trackShared(
      new THREE.MeshBasicMaterial({
        color: 0x7dd3fc,
        transparent: true,
        opacity: 0.06,
        side: THREE.DoubleSide,
        depthWrite: false,
      }),
    );
    this.trussLineMaterial = this.trackShared(
      new THREE.LineBasicMaterial({ color: 0x7dd3fc, transparent: true, opacity: 0.45 }),
    );
    this.gridLineMaterial = this.trackShared(new THREE.LineBasicMaterial({ color: 0xfacc15 }));
    this.railLineMaterial = this.trackShared(new THREE.LineBasicMaterial({ color: 0xef4444 }));
    this.pileHighlightMaterial = this.trackShared(
      new THREE.LineBasicMaterial({
        color: 0x4ade80,
        transparent: true,
        opacity: 1,
        depthTest: false,
        blending: THREE.AdditiveBlending,
      }),
    );

    // EdgesGeometry 只保留单位立方体的 12 条棱；临时 BoxGeometry 在生成线框后立即释放
    const highlightBox = new THREE.BoxGeometry(1, 1, 1);
    const highlightEdges = this.trackShared(new THREE.EdgesGeometry(highlightBox));
    highlightBox.dispose();
    this.pileHighlight = new THREE.LineSegments(highlightEdges, this.pileHighlightMaterial);
    this.pileHighlight.name = 'PilePickHighlight';
    this.pileHighlight.visible = false;
    this.pileHighlight.renderOrder = 20;
    this.group.add(this.pileHighlight);
  }

  /** 根据跨间定义生成整套 BIM 结构 */
  loadBays(bays: BayDto[]): void {
    this.clear();
    this.bays = [...bays];
    for (const bay of this.bays) {
      this.buildBay(bay);
    }
  }

  /** 当前跨间列表 */
  getBays(): BayDto[] {
    return this.bays;
  }

  /** 龙门吊骨骼列表 */
  getCranes(): CraneRig[] {
    return this.cranes;
  }

  /** 可被射线命中的实体表面 */
  getPickTargets(): THREE.Object3D[] {
    return this.pickTargets;
  }

  /**
   * 根据射线与场景表面的世界交点 (x, z) 查找堆位。
   * 图形学原理：先把三维交点投影到 XZ 地面平面，问题就从“射线-网格求交”
   * 退化为“点-轴对齐矩形包含测试”；未直接命中时，再按点到矩形边界的最短距离取最近堆位。
   */
  findPileAt(x: number, z: number, maxDistance = Number.POSITIVE_INFINITY): PileDto | null {
    let nearest: PileFootprint | null = null;
    let nearestDistance = Number.POSITIVE_INFINITY;

    for (const footprint of this.pileFootprints.values()) {
      const deltaX = Math.max(footprint.minX - x, 0, x - footprint.maxX);
      const deltaZ = Math.max(footprint.minZ - z, 0, z - footprint.maxZ);
      const distance = Math.hypot(deltaX, deltaZ);
      if (distance === 0) return footprint.pile;
      if (distance < nearestDistance) {
        nearest = footprint;
        nearestDistance = distance;
      }
    }

    return nearest && nearestDistance <= maxDistance ? nearest.pile : null;
  }

  /** 显示目标堆位绿色发光框；高度随当前层数增长，空垛也保留最小可见高度 */
  showPileHighlight(pile: PileDto): void {
    const footprint = this.pileFootprints.get(pile.pileId);
    if (!footprint) {
      this.hidePileHighlight();
      return;
    }

    const height = Math.max(1.4, pile.currentLayers * 0.18 + 0.6);
    this.pileHighlight.position.set(footprint.centerX, height / 2 + 0.03, footprint.centerZ);
    this.pileHighlight.scale.set(
      footprint.maxX - footprint.minX,
      height,
      footprint.maxZ - footprint.minZ,
    );
    this.pileHighlight.visible = true;
  }

  /** 隐藏目标堆位选框 */
  hidePileHighlight(): void {
    this.pileHighlight.visible = false;
  }

  /** 释放全部 GPU 资源 */
  dispose(): void {
    this.clear();
    for (const item of this.sharedDisposables) {
      item.dispose();
    }
    this.sharedDisposables.length = 0;
    this.group.clear();
  }

  private clear(): void {
    this.group.clear();
    this.pickTargets.length = 0;
    this.cranes.length = 0;
    this.bays = [];
    this.pileFootprints.clear();
    this.pileHighlight.visible = false;
    // group.clear() 会移除所有子节点；共享选框需重新挂回，供下一次 loadBays 继续使用
    this.group.add(this.pileHighlight);
    for (const item of this.disposables) {
      item.dispose();
    }
    this.disposables.length = 0;
  }

  private track<T extends { dispose(): void }>(resource: T): T {
    this.disposables.push(resource);
    return resource;
  }

  private trackShared<T extends { dispose(): void }>(resource: T): T {
    this.sharedDisposables.push(resource);
    return resource;
  }

  private buildBay(bay: BayDto): void {
    const bayGroup = new THREE.Group();
    bayGroup.name = `Bay-${bay.bayId}`;
    this.group.add(bayGroup);

    const centerX = bay.originX + bay.lengthX / 2;
    const centerZ = bay.originZ + bay.widthZ / 2;
    const railY = bay.craneRailHeightY;
    const spanHalf = bay.craneSpanZ / 2;

    this.buildColumns(bayGroup, bay, centerZ, railY, spanHalf);
    this.buildRunwayBeams(bayGroup, bay, centerZ, railY, spanHalf);
    this.buildRoofTruss(bayGroup, bay, centerZ, railY, spanHalf);
    this.buildPileGridAndSleepers(bayGroup, bay);
    this.buildConveyor(bayGroup, bay, centerZ);
    this.buildCrane(bay, centerZ, railY, spanHalf);
    this.buildBayLabel(bayGroup, bay, centerX, centerZ, railY);
  }

  /**
   * 跨区标识牌：CanvasTexture + Sprite，醒目显示 BAY 名称/编号。
   * 原理：Sprite 在顶点着色器里会去掉视图矩阵的旋转分量，所以牌子永远正对镜头；
   * 文字先画到 2D Canvas 再作为纹理贴上去，既能用系统字体，又只占一次 DrawCall。
   */
  private buildBayLabel(
    bayGroup: THREE.Group,
    bay: BayDto,
    centerX: number,
    centerZ: number,
    railY: number,
  ): void {
    if (typeof document === 'undefined') return;

    const rawName = (bay.name || bay.bayId || '').trim();
    const primary = rawName.replace(/跨$/, '').trim() || rawName;
    if (!primary) return;

    const canvas = document.createElement('canvas');
    canvas.width = 384;
    canvas.height = 176;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    // 高通透半透明底牌 + 柔和青色边框，不遮挡后方钢板
    ctx.fillStyle = 'rgba(8, 22, 42, 0.34)';
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    ctx.save();
    ctx.shadowColor = 'rgba(56, 189, 248, 0.7)';
    ctx.shadowBlur = 12;
    ctx.strokeStyle = 'rgba(56, 189, 248, 0.68)';
    ctx.lineWidth = 6;
    ctx.strokeRect(6, 6, canvas.width - 12, canvas.height - 12);
    ctx.restore();

    // 主标题：仅显示真实 BAY 名（如 A、B、WA）；文字过宽时自动缩小字号
    let fontSize = 112;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillStyle = 'rgba(224, 242, 254, 0.94)';
    do {
      ctx.font = `bold ${fontSize}px Microsoft YaHei, PingFang SC, sans-serif`;
      fontSize -= 6;
    } while (ctx.measureText(primary).width > canvas.width - 48 && fontSize > 36);
    ctx.fillText(primary, canvas.width / 2, canvas.height / 2);

    const texture = this.track(new THREE.CanvasTexture(canvas));
    texture.colorSpace = THREE.SRGBColorSpace;
    const material = this.track(
      new THREE.SpriteMaterial({
        map: texture,
        transparent: true,
        opacity: 0.78,
        depthWrite: false,
      }),
    );
    const sprite = new THREE.Sprite(material);
    sprite.name = `BayLabel-${bay.bayId}`;
    // 悬在厂房顶部上方：俯瞰与全景视角都能直接看到
    sprite.position.set(centerX, railY + ROOF_CLEARANCE_M + 8, centerZ);
    // 牌宽克制且随跨间长度适度缩放，清晰但不遮挡堆场
    const plateWidth = Math.min(Math.max(bay.lengthX * 0.16, 16), 44);
    sprite.scale.set(plateWidth, (plateWidth * canvas.height) / canvas.width, 1);
    bayGroup.add(sprite);
  }

  /** 两侧 H 型钢立柱阵列（InstancedMesh，一次 DrawCall） */
  private buildColumns(
    bayGroup: THREE.Group,
    bay: BayDto,
    centerZ: number,
    railY: number,
    spanHalf: number,
  ): void {
    const columnHeight = railY + ROOF_CLEARANCE_M;
    const geometry = this.track(createHColumnGeometry(columnHeight));

    const xPositions: number[] = [];
    const count = Math.max(2, Math.round(bay.lengthX / COLUMN_SPACING_M) + 1);
    for (let i = 0; i < count; i++) {
      xPositions.push(bay.originX + (bay.lengthX * i) / (count - 1));
    }

    const mesh = new THREE.InstancedMesh(geometry, this.steelMaterial, xPositions.length * 2);
    mesh.name = `Columns-${bay.bayId}`;
    const matrix = new THREE.Matrix4();
    let index = 0;
    for (const x of xPositions) {
      for (const side of [-1, 1]) {
        // 实例矩阵 = 纯平移：把挤出好的 H 型钢立柱放到 (x, 0, centerZ ± 跨距/2)
        matrix.makeTranslation(x, 0, centerZ + side * spanHalf);
        mesh.setMatrixAt(index++, matrix);
      }
    }
    mesh.instanceMatrix.needsUpdate = true;
    mesh.computeBoundingSphere();
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    bayGroup.add(mesh);
    this.pickTargets.push(mesh);
  }

  /** 高空吊车梁 + 轨道 + 红色安全走道 */
  private buildRunwayBeams(
    bayGroup: THREE.Group,
    bay: BayDto,
    centerZ: number,
    railY: number,
    spanHalf: number,
  ): void {
    const beamLength = bay.lengthX + 6;
    const beamGeo = this.track(new THREE.BoxGeometry(beamLength, 1.2, 0.6));
    const railGeo = this.track(new THREE.BoxGeometry(beamLength, 0.15, 0.15));
    const walkwayGeo = this.track(new THREE.BoxGeometry(beamLength, 0.06, 0.9));

    for (const side of [-1, 1]) {
      const z = centerZ + side * spanHalf;

      // 吊车梁：顶面正好在轨道高度 railY
      const beam = new THREE.Mesh(beamGeo, this.darkSteelMaterial);
      beam.position.set(bay.originX + bay.lengthX / 2, railY - 0.6, z);
      beam.castShadow = true;
      beam.receiveShadow = true;
      beam.name = `CraneBeam-${bay.bayId}`;
      bayGroup.add(beam);
      this.pickTargets.push(beam);

      const rail = new THREE.Mesh(railGeo, this.steelMaterial);
      rail.position.set(bay.originX + bay.lengthX / 2, railY + 0.075, z);
      bayGroup.add(rail);

      // 红色安全走道：悬挑在吊车梁外侧
      const walkway = new THREE.Mesh(walkwayGeo, this.redSafetyMaterial);
      walkway.position.set(bay.originX + bay.lengthX / 2, railY - 0.03, z + side * 0.75);
      bayGroup.add(walkway);

      // 红色安全栏杆：两道横杆（线框，1 次 DrawCall）
      const railZ = z + side * 1.2;
      const xStart = bay.originX - 3;
      const xEnd = bay.originX + bay.lengthX + 3;
      const points: THREE.Vector3[] = [
        new THREE.Vector3(xStart, railY + 1.05, railZ),
        new THREE.Vector3(xEnd, railY + 1.05, railZ),
        new THREE.Vector3(xStart, railY + 0.55, railZ),
        new THREE.Vector3(xEnd, railY + 0.55, railZ),
      ];
      const railLineGeo = this.track(new THREE.BufferGeometry().setFromPoints(points));
      bayGroup.add(new THREE.LineSegments(railLineGeo, this.railLineMaterial));
    }
  }

  /** 半透明采光顶棚 + 钢桁架线框 */
  private buildRoofTruss(
    bayGroup: THREE.Group,
    bay: BayDto,
    centerZ: number,
    railY: number,
    spanHalf: number,
  ): void {
    const bottomY = railY + ROOF_CLEARANCE_M - 1.4;
    const topY = railY + ROOF_CLEARANCE_M;
    const xStart = bay.originX - 3;
    const xEnd = bay.originX + bay.lengthX + 3;
    const zStart = centerZ - spanHalf - 1.5;
    const zEnd = centerZ + spanHalf + 1.5;

    const roofGeo = this.track(new THREE.PlaneGeometry(xEnd - xStart, zEnd - zStart));
    roofGeo.rotateX(-Math.PI / 2);
    const roof = new THREE.Mesh(roofGeo, this.roofMaterial);
    roof.position.set((xStart + xEnd) / 2, topY, centerZ);
    roof.name = `Roof-${bay.bayId}`;
    bayGroup.add(roof);

    // 桁架线框：每隔一个柱距一榀横向桁架 + 沿 X 的纵向檩条
    const segments: THREE.Vector3[] = [];
    const frameCount = Math.max(2, Math.round((xEnd - xStart) / COLUMN_SPACING_M) + 1);
    for (let i = 0; i < frameCount; i++) {
      const x = xStart + ((xEnd - xStart) * i) / (frameCount - 1);
      // 下弦、上弦
      segments.push(new THREE.Vector3(x, bottomY, zStart), new THREE.Vector3(x, bottomY, zEnd));
      segments.push(new THREE.Vector3(x, topY, zStart), new THREE.Vector3(x, topY, zEnd));
      // 两端竖杆
      segments.push(new THREE.Vector3(x, bottomY, zStart), new THREE.Vector3(x, topY, zStart));
      segments.push(new THREE.Vector3(x, bottomY, zEnd), new THREE.Vector3(x, topY, zEnd));
      // 腹杆（斜撑）：把下弦中点与上弦两端相连，形成三角稳定结构
      const midZ = (zStart + zEnd) / 2;
      segments.push(new THREE.Vector3(x, bottomY, midZ), new THREE.Vector3(x, topY, zStart));
      segments.push(new THREE.Vector3(x, bottomY, midZ), new THREE.Vector3(x, topY, zEnd));
    }
    for (const z of [zStart, centerZ, zEnd]) {
      segments.push(new THREE.Vector3(xStart, topY, z), new THREE.Vector3(xEnd, topY, z));
      segments.push(new THREE.Vector3(xStart, bottomY, z), new THREE.Vector3(xEnd, bottomY, z));
    }

    const trussGeo = this.track(new THREE.BufferGeometry().setFromPoints(segments));
    const truss = new THREE.LineSegments(trussGeo, this.trussLineMaterial);
    truss.name = `RoofTruss-${bay.bayId}`;
    bayGroup.add(truss);
  }

  /** 地面黄色垛位网格标线 + 垛位编号贴图 + 底部枕木 */
  private buildPileGridAndSleepers(bayGroup: THREE.Group, bay: BayDto): void {
    const piles = bay.piles ?? [];
    if (piles.length === 0) return;

    const { cellX, cellZ } = derivePileCellSize(piles);
    const halfX = (cellX / 2) * 0.92;
    const halfZ = (cellZ / 2) * 0.92;

    // 平面索引使用完整格子范围（不是 92% 的黄色标线范围），保证点在格子边缘时也能稳定命中
    for (const pile of piles) {
      this.pileFootprints.set(pile.pileId, {
        pile,
        minX: pile.centerX - cellX / 2,
        maxX: pile.centerX + cellX / 2,
        minZ: pile.centerZ - cellZ / 2,
        maxZ: pile.centerZ + cellZ / 2,
        centerX: pile.centerX,
        centerZ: pile.centerZ,
      });
    }

    // 1) 黄色垛位网格标线（LineSegments，1 次 DrawCall）
    const gridPoints: THREE.Vector3[] = [];
    for (const pile of piles) {
      const y = 0.03;
      const x0 = pile.centerX - halfX;
      const x1 = pile.centerX + halfX;
      const z0 = pile.centerZ - halfZ;
      const z1 = pile.centerZ + halfZ;
      gridPoints.push(
        new THREE.Vector3(x0, y, z0),
        new THREE.Vector3(x1, y, z0),
        new THREE.Vector3(x1, y, z0),
        new THREE.Vector3(x1, y, z1),
        new THREE.Vector3(x1, y, z1),
        new THREE.Vector3(x0, y, z1),
        new THREE.Vector3(x0, y, z1),
        new THREE.Vector3(x0, y, z0),
      );
    }
    const gridGeo = this.track(new THREE.BufferGeometry().setFromPoints(gridPoints));
    const grid = new THREE.LineSegments(gridGeo, this.gridLineMaterial);
    grid.name = `PileGrid-${bay.bayId}`;
    bayGroup.add(grid);

    // 2) 枕木：每垛 3 根，沿 Z 方向铺设，顶面高度 = 0.12m
    const sleeperGeo = this.track(new THREE.BoxGeometry(1, 1, 1));
    const sleepers = new THREE.InstancedMesh(sleeperGeo, this.timberMaterial, piles.length * 3);
    sleepers.name = `Sleepers-${bay.bayId}`;
    const matrix = new THREE.Matrix4();
    const position = new THREE.Vector3();
    const scale = new THREE.Vector3();
    const quaternion = new THREE.Quaternion();
    let index = 0;
    for (const pile of piles) {
      for (const offset of [-0.32, 0, 0.32]) {
        position.set(pile.centerX + offset * cellX, PILLOW_HEIGHT_M / 2, pile.centerZ);
        scale.set(0.25, PILLOW_HEIGHT_M, halfZ * 2);
        matrix.compose(position, quaternion, scale);
        sleepers.setMatrixAt(index++, matrix);
      }
    }
    sleepers.instanceMatrix.needsUpdate = true;
    sleepers.computeBoundingSphere();
    sleepers.castShadow = true;
    sleepers.receiveShadow = true;
    bayGroup.add(sleepers);
    this.pickTargets.push(sleepers);

    // 3) 垛位编号贴图：一张 Canvas 覆盖整跨地面，按真实米制坐标把编号画到对应垛位
    this.buildPileLabels(bayGroup, bay, piles, cellX, cellZ);
  }

  private buildPileLabels(
    bayGroup: THREE.Group,
    bay: BayDto,
    piles: PileDto[],
    cellX: number,
    cellZ: number,
  ): void {
    if (typeof document === 'undefined') return;

    let minX = Number.POSITIVE_INFINITY;
    let maxX = Number.NEGATIVE_INFINITY;
    let minZ = Number.POSITIVE_INFINITY;
    let maxZ = Number.NEGATIVE_INFINITY;
    for (const pile of piles) {
      minX = Math.min(minX, pile.centerX - cellX / 2);
      maxX = Math.max(maxX, pile.centerX + cellX / 2);
      minZ = Math.min(minZ, pile.centerZ - cellZ / 2);
      maxZ = Math.max(maxZ, pile.centerZ + cellZ / 2);
    }
    const widthM = maxX - minX;
    const depthM = maxZ - minZ;
    if (widthM <= 0 || depthM <= 0) return;

    const pxPerMeter = Math.min(12, Math.max(4, Math.floor(4096 / widthM)));
    const canvas = document.createElement('canvas');
    canvas.width = Math.max(64, Math.round(widthM * pxPerMeter));
    canvas.height = Math.max(64, Math.round(depthM * pxPerMeter));
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    ctx.clearRect(0, 0, canvas.width, canvas.height);
    ctx.fillStyle = 'rgba(250, 204, 21, 0.85)';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    const fontPx = Math.max(10, Math.round(Math.min(cellX, cellZ) * pxPerMeter * 0.28));
    ctx.font = `bold ${fontPx}px 'Consolas', 'Menlo', monospace`;

    for (const pile of piles) {
      const px = (pile.centerX - minX) * pxPerMeter;
      const py = (pile.centerZ - minZ) * pxPerMeter;
      // 编号画在垛位格子的前缘，避免被钢板盖住
      ctx.fillText(pile.pileId, px, py + (cellZ * pxPerMeter) / 2 - fontPx * 0.6);
    }

    const texture = this.track(new THREE.CanvasTexture(canvas));
    texture.colorSpace = THREE.SRGBColorSpace;
    texture.anisotropy = 4;

    const planeGeo = this.track(new THREE.PlaneGeometry(widthM, depthM));
    planeGeo.rotateX(-Math.PI / 2);
    const planeMat = this.track(
      new THREE.MeshBasicMaterial({
        map: texture,
        transparent: true,
        depthWrite: false,
        side: THREE.DoubleSide,
      }),
    );
    const plane = new THREE.Mesh(planeGeo, planeMat);
    plane.position.set((minX + maxX) / 2, 0.04, (minZ + maxZ) / 2);
    plane.name = `PileLabels-${bay.bayId}`;
    bayGroup.add(plane);
  }

  /** 东端通往预处理车间的输送辊道 */
  private buildConveyor(bayGroup: THREE.Group, bay: BayDto, centerZ: number): void {
    const startX = bay.originX + bay.lengthX + 1.5;
    const length = 22;
    const width = 3.2;
    const rollerTopY = 0.95;

    const frameGeo = this.track(new THREE.BoxGeometry(length, 0.25, 0.18));
    for (const side of [-1, 1]) {
      const frame = new THREE.Mesh(frameGeo, this.darkSteelMaterial);
      frame.position.set(startX + length / 2, rollerTopY - 0.25, centerZ + (side * width) / 2);
      bayGroup.add(frame);
      this.pickTargets.push(frame);
    }

    // 辊子：圆柱默认沿 Y 轴，绕 X 轴旋转 90° 后躺平沿 Z 轴
    const rollerGeo = this.track(new THREE.CylinderGeometry(0.11, 0.11, width - 0.2, 12));
    rollerGeo.rotateX(Math.PI / 2);
    const rollerCount = Math.floor(length / 0.9);
    const rollers = new THREE.InstancedMesh(rollerGeo, this.steelMaterial, rollerCount);
    rollers.name = `ConveyorRollers-${bay.bayId}`;
    const matrix = new THREE.Matrix4();
    for (let i = 0; i < rollerCount; i++) {
      matrix.makeTranslation(startX + 0.6 + i * 0.9, rollerTopY - 0.11, centerZ);
      rollers.setMatrixAt(i, matrix);
    }
    rollers.instanceMatrix.needsUpdate = true;
    rollers.computeBoundingSphere();
    bayGroup.add(rollers);
    this.pickTargets.push(rollers);

    // 支腿
    const legGeo = this.track(new THREE.BoxGeometry(0.2, rollerTopY - 0.3, 0.2));
    const legCount = Math.floor(length / 5) + 1;
    const legs = new THREE.InstancedMesh(legGeo, this.darkSteelMaterial, legCount * 2);
    let index = 0;
    for (let i = 0; i < legCount; i++) {
      const x = startX + (length * i) / Math.max(1, legCount - 1);
      for (const side of [-1, 1]) {
        matrix.makeTranslation(x, (rollerTopY - 0.3) / 2, centerZ + (side * width) / 2);
        legs.setMatrixAt(index++, matrix);
      }
    }
    legs.instanceMatrix.needsUpdate = true;
    legs.computeBoundingSphere();
    bayGroup.add(legs);
  }

  /** 双梁电磁龙门吊：大车 Group → 小车 Group → 吊具 Group 三级父子层级 */
  private buildCrane(bay: BayDto, centerZ: number, railY: number, spanHalf: number): void {
    const restX = Number.isFinite(bay.craneRestX)
      ? bay.craneRestX
      : bay.originX + bay.lengthX * 0.5;

    // —— 一级：大车（沿 X 行走）——
    const gantry = new THREE.Group();
    gantry.name = 'CraneGantry';
    gantry.position.set(restX, railY, centerZ);
    this.group.add(gantry);

    // 大车端梁：沿 X 方向横跨两根轨道，轮箱压在轨道面上
    const endBeamGeo = this.track(new THREE.BoxGeometry(7, 0.9, 0.8));
    for (const side of [-1, 1]) {
      const endBeam = new THREE.Mesh(endBeamGeo, this.yellowMaterial);
      endBeam.position.set(0, 0.6, side * spanHalf);
      endBeam.castShadow = true;
      gantry.add(endBeam);
      this.pickTargets.push(endBeam);
    }

    // 双主梁：沿 Z 方向跨越整个厂房跨度
    const girderLength = bay.craneSpanZ + 3;
    const girderGeo = this.track(new THREE.BoxGeometry(1.0, 1.6, girderLength));
    for (const side of [-1, 1]) {
      const girder = new THREE.Mesh(girderGeo, this.yellowMaterial);
      girder.position.set(side * 2.4, 1.05 + 0.8, 0);
      girder.castShadow = true;
      girder.receiveShadow = true;
      gantry.add(girder);
      this.pickTargets.push(girder);
    }

    // —— 二级：小车（沿 Z 行走，挂在主梁顶面）——
    const trolley = new THREE.Group();
    trolley.name = 'CraneTrolley';
    trolley.position.set(0, 1.05 + 1.6, 0);
    gantry.add(trolley);

    const trolleyGeo = this.track(new THREE.BoxGeometry(5.6, 0.8, 3.4));
    const trolleyBody = new THREE.Mesh(trolleyGeo, this.darkSteelMaterial);
    trolleyBody.position.set(0, 0.4, 0);
    trolley.add(trolleyBody);
    this.pickTargets.push(trolleyBody);

    // 卷筒
    const drumGeo = this.track(new THREE.CylinderGeometry(0.45, 0.45, 3.6, 16));
    drumGeo.rotateZ(Math.PI / 2);
    const drum = new THREE.Mesh(drumGeo, this.steelMaterial);
    drum.position.set(0, 1.05, 0);
    trolley.add(drum);

    // 司机室：悬挂在小车一侧，crane_cab 视角就取自这里
    const cabGeo = this.track(new THREE.BoxGeometry(2.2, 2.0, 2.2));
    const cab = new THREE.Mesh(cabGeo, this.steelMaterial);
    cab.position.set(0, -1.4, 2.6);
    cab.name = 'CraneCab';
    trolley.add(cab);
    this.pickTargets.push(cab);

    // —— 三级：吊具（沿 Y 升降）——
    const spreader = new THREE.Group();
    spreader.name = 'CraneSpreader';
    // 吊具中心离地 SPREADER_REST_Y：既高于钢板垛顶，又给钢丝绳留出足够长度
    const trolleyWorldY = railY + 1.05 + 1.6;
    spreader.position.set(0, SPREADER_REST_Y - trolleyWorldY, 0);
    trolley.add(spreader);

    // 底部黄色电磁吸盘横梁：沿 X 方向，长度与 12m 钢板匹配
    const beamGeo = this.track(new THREE.BoxGeometry(12, 0.5, 2.8));
    const spreaderBeam = new THREE.Mesh(beamGeo, this.yellowMaterial);
    spreaderBeam.position.set(0, 0, 0);
    spreaderBeam.castShadow = true;
    spreaderBeam.receiveShadow = true;
    spreader.add(spreaderBeam);
    this.pickTargets.push(spreaderBeam);

    const magnetGeo = this.track(new THREE.CylinderGeometry(0.55, 0.55, 0.3, 20));
    for (const x of [-4.5, -1.5, 1.5, 4.5]) {
      for (const z of [-0.8, 0.8]) {
        const magnet = new THREE.Mesh(magnetGeo, this.darkSteelMaterial);
        magnet.position.set(x, -0.4, z);
        spreader.add(magnet);
      }
    }

    // 钢丝绳：从小车垂到吊具。绳子挂在吊具 Group 下并向上延伸，
    // 这样 M2 只需改吊具 position.y，绳子会自动跟随（长度由缩放决定）。
    const ropeLength = trolleyWorldY - SPREADER_REST_Y;
    const ropeGeo = this.track(new THREE.CylinderGeometry(0.04, 0.04, 1, 8));
    for (const x of [-1.2, 1.2]) {
      for (const z of [-1.0, 1.0]) {
        const rope = new THREE.Mesh(ropeGeo, this.darkSteelMaterial);
        rope.position.set(x, ropeLength / 2, z);
        rope.scale.set(1, ropeLength, 1);
        spreader.add(rope);
      }
    }

    const rig: CraneRig = {
      bayId: bay.bayId,
      gantry,
      trolley,
      spreader,
      getCabWorldPosition: (target = new THREE.Vector3()): THREE.Vector3 => {
        // 司机室位于小车下方，需先刷新世界矩阵再取世界坐标
        trolley.updateWorldMatrix(true, true);
        return target.set(0, -1.4, 2.6).applyMatrix4(trolley.matrixWorld);
      },
      getLookTarget: (target = new THREE.Vector3()): THREE.Vector3 => {
        spreader.updateWorldMatrix(true, true);
        const spreaderWorld = target.set(0, 0, 0).applyMatrix4(spreader.matrixWorld);
        // 俯视作业面：取吊具正下方的地面点
        return spreaderWorld.setY(0);
      },
    };
    this.cranes.push(rig);
  }
}

/** 生成 H 型钢立柱几何体：工字截面挤出 + 绕 X 轴旋转成竖直 */
function createHColumnGeometry(height: number): THREE.BufferGeometry {
  const flangeWidth = 0.5;
  const depth = 0.6;
  const flangeThickness = 0.07;
  const webThickness = 0.05;
  const hw = flangeWidth / 2;
  const hd = depth / 2;
  const ht = webThickness / 2;

  const shape = new THREE.Shape();
  shape.moveTo(-hw, -hd);
  shape.lineTo(hw, -hd);
  shape.lineTo(hw, -hd + flangeThickness);
  shape.lineTo(ht, -hd + flangeThickness);
  shape.lineTo(ht, hd - flangeThickness);
  shape.lineTo(hw, hd - flangeThickness);
  shape.lineTo(hw, hd);
  shape.lineTo(-hw, hd);
  shape.lineTo(-hw, hd - flangeThickness);
  shape.lineTo(-ht, hd - flangeThickness);
  shape.lineTo(-ht, -hd + flangeThickness);
  shape.lineTo(-hw, -hd + flangeThickness);
  shape.closePath();

  const geometry = new THREE.ExtrudeGeometry(shape, { depth: height, bevelEnabled: false });
  // 挤出方向 +Z → 旋转后变成 +Y（竖直向上）
  geometry.rotateX(-Math.PI / 2);
  return geometry;
}

/** 由垛位中心坐标反推垛位格子尺寸（最小间距），用于画网格与铺枕木 */
function derivePileCellSize(piles: PileDto[]): { cellX: number; cellZ: number } {
  const minDelta = (values: number[], fallback: number): number => {
    const sorted = [...new Set(values)].sort((a, b) => a - b);
    let best = Number.POSITIVE_INFINITY;
    for (let i = 1; i < sorted.length; i++) {
      const delta = sorted[i] - sorted[i - 1];
      if (delta > 0.01 && delta < best) best = delta;
    }
    return Number.isFinite(best) ? best : fallback;
  };

  return {
    cellX: minDelta(
      piles.map((pile) => pile.centerX),
      14,
    ),
    cellZ: minDelta(
      piles.map((pile) => pile.centerZ),
      3.6,
    ),
  };
}
