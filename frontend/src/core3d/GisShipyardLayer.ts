/**
 * GisShipyardLayer.ts —— 船厂 GIS 分区底图层
 *
 * 【图形学原理：GIS 平面数据如何变成三维体块】
 * GeoJSON 给的是"平面坐标 + 高度属性"，本身没有三维信息。
 * 我们用 THREE.Shape 把 [x, z] 多边形描成二维轮廓，再用 ExtrudeGeometry 沿法线挤出 height 米，
 * 得到一个"有屋顶、有侧墙"的体块 —— 这正是 BIM 里"二维底图 + 标高 = 体量模型"的最小实现。
 *
 * 【图形学原理：为什么要 rotateX(-90°)】
 * Shape 工作在 XY 平面，挤出方向是 +Z；而我们的世界是 Y 轴向上。
 * 绕 X 轴旋转 -90° 后：(x, y, z) → (x, z, -y)：
 *   - 挤出方向 +Z 变成 +Y（向上生长）；
 *   - 轮廓的 y 分量取负号才能还原成世界的 Z（所以 Shape 里写 (x, -z)）。
 *
 * 【图形学原理：EdgesGeometry 发光轮廓】
 * 半透明体块叠在深色地面上边界模糊，用 EdgesGeometry 只提取"折角大于阈值的棱边"，
 * 再用 LineSegments 画出来，就得到数字孪生常见的"科技线框 + 半透明体"观感。
 */

import * as THREE from 'three';
import type { GisFeatureCollection, GisZoneCategory, GisZoneFeature } from '../types/yard';
import { geoRingBounds, geoRingCenter, geoRingToPoints3D, type PlanarBounds } from './CoordTransform';

/** 分区类别 → 主题色 */
const ZONE_COLORS: Readonly<Record<GisZoneCategory, number>> = {
  quayside: 0x38bdf8,
  steel_yard: 0x22d3ee,
  pretreatment: 0x10b981,
  cutting_shop: 0xf59e0b,
  block_shop: 0xa78bfa,
};

/** 分区运行时信息（拾取与相机取景用） */
export interface GisZoneInfo {
  zoneId: string;
  name: string;
  category: GisZoneCategory;
  height: number;
  bounds: PlanarBounds;
  center: { x: number; z: number };
}

export type ZoneClickCallback = (zoneId: string, category: GisZoneCategory) => void;

export class GisShipyardLayer {
  /** 本图层所有对象的挂载点 */
  readonly group: THREE.Group = new THREE.Group();

  private readonly zones = new Map<string, GisZoneInfo>();

  /** 可被射线命中的分区对象（体块 + 堆场地面高亮填充面） */
  private readonly zonePickTargets: THREE.Object3D[] = [];

  private onZoneClicked: ZoneClickCallback | null = null;

  /** 本图层自己创建的几何/材质/纹理，dispose 时统一释放 */
  private readonly disposables: Array<{ dispose(): void }> = [];

  constructor(onZoneClicked?: ZoneClickCallback) {
    this.group.name = 'GisShipyardLayer';
    this.onZoneClicked = onZoneClicked ?? null;
  }

  /** 注册分区点击回调 */
  setZoneClickCallback(callback: ZoneClickCallback | null): void {
    this.onZoneClicked = callback;
  }

  /** 解析 GeoJSON 分区集合并生成底图 */
  loadZones(geojson: GisFeatureCollection): void {
    this.clearZones();

    const features = geojson?.features ?? [];
    let minX = Number.POSITIVE_INFINITY;
    let maxX = Number.NEGATIVE_INFINITY;
    let minZ = Number.POSITIVE_INFINITY;
    let maxZ = Number.NEGATIVE_INFINITY;
    let quaysideMinX = Number.POSITIVE_INFINITY;

    for (const feature of features) {
      const ring = feature.geometry?.coordinates?.[0] ?? [];
      const bounds = geoRingBounds(ring);
      minX = Math.min(minX, bounds.minX);
      maxX = Math.max(maxX, bounds.maxX);
      minZ = Math.min(minZ, bounds.minZ);
      maxZ = Math.max(maxZ, bounds.maxZ);
      if (feature.properties?.category === 'quayside') {
        quaysideMinX = Math.min(quaysideMinX, bounds.minX);
      }

      const info: GisZoneInfo = {
        zoneId: feature.properties?.zoneId ?? 'UNKNOWN',
        name: feature.properties?.name ?? '未命名分区',
        category: feature.properties?.category ?? 'steel_yard',
        height: Number(feature.properties?.height ?? 0),
        bounds,
        center: geoRingCenter(ring),
      };
      this.zones.set(info.zoneId, info);

      if (info.category === 'steel_yard') {
        this.buildYardBoundary(feature, info);
      } else {
        this.buildZoneBuilding(feature, info);
      }
    }

    // 内容范围为空时给出保底范围，保证地面/水面/道路始终存在
    if (!Number.isFinite(minX)) {
      minX = 0;
      maxX = 240;
      minZ = 0;
      maxZ = 80;
    }
    if (!Number.isFinite(quaysideMinX)) {
      quaysideMinX = minX - 60;
    }

    this.buildGround(minX, maxX, minZ, maxZ);
    this.buildWater(quaysideMinX, minZ, maxZ);
    this.buildRoads(minX, maxX, minZ, maxZ);
  }

  /** 所有分区的联合包围盒（鸟瞰取景用） */
  getContentBounds(): PlanarBounds | null {
    if (this.zones.size === 0) return null;
    let minX = Number.POSITIVE_INFINITY;
    let maxX = Number.NEGATIVE_INFINITY;
    let minZ = Number.POSITIVE_INFINITY;
    let maxZ = Number.NEGATIVE_INFINITY;
    for (const zone of this.zones.values()) {
      minX = Math.min(minX, zone.bounds.minX);
      maxX = Math.max(maxX, zone.bounds.maxX);
      minZ = Math.min(minZ, zone.bounds.minZ);
      maxZ = Math.max(maxZ, zone.bounds.maxZ);
    }
    return { minX, maxX, minZ, maxZ };
  }

  /** 按 zoneId 查询分区信息 */
  getZoneInfo(zoneId: string): GisZoneInfo | undefined {
    return this.zones.get(zoneId);
  }

  /** 按类别查询分区（相机预设用，例如找 steel_yard） */
  findZoneByCategory(category: GisZoneCategory): GisZoneInfo | undefined {
    for (const zone of this.zones.values()) {
      if (zone.category === category) return zone;
    }
    return undefined;
  }

  /** 可被射线命中的分区对象（测距工具取点也需要） */
  getZonePickTargets(): THREE.Object3D[] {
    return this.zonePickTargets;
  }

  /**
   * 射线拾取分区：命中后触发 onZoneClicked。
   * 原理：Raycaster 沿相机射线与对象求最近交点，取第一个命中对象的 userData.zone 即可。
   */
  pickZone(raycaster: THREE.Raycaster): GisZoneInfo | null {
    if (this.zonePickTargets.length === 0) return null;
    const hits = raycaster.intersectObjects(this.zonePickTargets, false);
    if (hits.length === 0) return null;
    const info = this.resolveZone(hits[0].object);
    if (info) {
      this.onZoneClicked?.(info.zoneId, info.category);
    }
    return info;
  }

  /** 从命中对象反查分区信息 */
  resolveZone(object: THREE.Object3D | null): GisZoneInfo | null {
    let current: THREE.Object3D | null = object;
    while (current) {
      const zoneId = current.userData?.zoneId as string | undefined;
      if (zoneId && this.zones.has(zoneId)) {
        return this.zones.get(zoneId) ?? null;
      }
      current = current.parent;
    }
    return null;
  }

  /** 释放本图层资源 */
  dispose(): void {
    this.clearZones();
    this.group.clear();
  }

  private clearZones(): void {
    this.group.clear();
    this.zonePickTargets.length = 0;
    this.zones.clear();
    for (const item of this.disposables) {
      item.dispose();
    }
    this.disposables.length = 0;
  }

  private track<T extends { dispose(): void }>(resource: T): T {
    this.disposables.push(resource);
    return resource;
  }

  /** 深色工业海港地面 + 10m 网格 */
  private buildGround(minX: number, maxX: number, minZ: number, maxZ: number): void {
    const margin = 220;
    const widthX = maxX - minX + margin * 2;
    const widthZ = maxZ - minZ + margin * 2;
    const centerX = (minX + maxX) / 2;
    const centerZ = (minZ + maxZ) / 2;

    const groundGeo = this.track(new THREE.PlaneGeometry(widthX, widthZ));
    groundGeo.rotateX(-Math.PI / 2);
    const groundMat = this.track(
      new THREE.MeshStandardMaterial({ color: 0x111c2d, roughness: 0.88, metalness: 0.08 }),
    );
    const ground = new THREE.Mesh(groundGeo, groundMat);
    ground.position.set(centerX, -0.02, centerZ);
    ground.receiveShadow = true;
    ground.name = 'GisGround';
    this.group.add(ground);

    // 网格线：10m 一格，帮助读出"这块地有多长"
    const size = Math.max(widthX, widthZ);
    const divisions = Math.max(10, Math.round(size / 10));
    const grid = new THREE.GridHelper(size, divisions, 0x1e293b, 0x111c2e);
    grid.position.set(centerX, 0.01, centerZ);
    grid.name = 'GisGroundGrid';
    this.track(grid.geometry);
    const gridMaterials = Array.isArray(grid.material) ? grid.material : [grid.material];
    for (const material of gridMaterials) {
      this.track(material);
    }
    this.group.add(grid);
  }

  /** 西侧码头外的深蓝反光水面 */
  private buildWater(quaysideMinX: number, minZ: number, maxZ: number): void {
    const waterMaxX = quaysideMinX - 2;
    const waterMinX = waterMaxX - 320;
    const widthX = waterMaxX - waterMinX;
    const widthZ = maxZ - minZ + 440;
    const centerX = (waterMinX + waterMaxX) / 2;
    const centerZ = (minZ + maxZ) / 2;

    const waterGeo = this.track(new THREE.PlaneGeometry(widthX, widthZ));
    waterGeo.rotateX(-Math.PI / 2);
    // 高金属度 + 低粗糙度 = 镜面反光观感（真实水面还会叠法线扰动，M1 先用纯 PBR 参数）
    const waterMat = this.track(
      new THREE.MeshStandardMaterial({ color: 0x0c3559, roughness: 0.16, metalness: 0.78 }),
    );
    const water = new THREE.Mesh(waterGeo, waterMat);
    water.position.set(centerX, 0.02, centerZ);
    water.name = 'GisWater';
    this.group.add(water);

    // 岸线：一条亮青色细线，强调码头与水面的交界
    const shoreGeo = this.track(
      new THREE.BufferGeometry().setFromPoints([
        new THREE.Vector3(waterMaxX, 0.05, centerZ - widthZ / 2),
        new THREE.Vector3(waterMaxX, 0.05, centerZ + widthZ / 2),
      ]),
    );
    const shoreMat = this.track(new THREE.LineBasicMaterial({ color: 0x38bdf8 }));
    this.group.add(new THREE.Line(shoreGeo, shoreMat));
  }

  /** 厂区主干道路：深色沥青带 + 黄色虚线中心线 */
  private buildRoads(minX: number, maxX: number, minZ: number, maxZ: number): void {
    const roadWidth = 10;
    const asphaltMat = this.track(
      new THREE.MeshStandardMaterial({ color: 0x182235, roughness: 0.9, metalness: 0.05 }),
    );
    const dashMat = this.track(
      new THREE.LineDashedMaterial({ color: 0xfacc15, dashSize: 4, gapSize: 4 }),
    );

    const addRoad = (startX: number, startZ: number, endX: number, endZ: number): void => {
      const length = Math.hypot(endX - startX, endZ - startZ);
      const geo = this.track(new THREE.PlaneGeometry(length, roadWidth));
      geo.rotateX(-Math.PI / 2);
      const road = new THREE.Mesh(geo, asphaltMat);
      road.position.set((startX + endX) / 2, 0.03, (startZ + endZ) / 2);
      road.rotation.y = -Math.atan2(endZ - startZ, endX - startX);
      road.receiveShadow = true;
      road.name = 'GisRoad';
      this.group.add(road);

      const dashGeo = this.track(
        new THREE.BufferGeometry().setFromPoints([
          new THREE.Vector3(startX, 0.06, startZ),
          new THREE.Vector3(endX, 0.06, endZ),
        ]),
      );
      const dash = new THREE.Line(dashGeo, dashMat);
      // LineDashedMaterial 必须先累计每段的"行进距离"，否则虚线不会断开
      dash.computeLineDistances();
      this.group.add(dash);
    };

    // 堆场南侧东西向主干道、堆场东侧南北向主干道
    const southZ = maxZ + 16;
    addRoad(minX - 40, southZ, maxX + 60, southZ);
    const eastX = maxX + 22;
    addRoad(eastX, minZ - 40, eastX, maxZ + 60);
  }

  /** 周边车间：半透明体块 + 发光棱边 + 顶部悬浮铭牌 */
  private buildZoneBuilding(feature: GisZoneFeature, info: GisZoneInfo): void {
    const ring = feature.geometry?.coordinates?.[0] ?? [];
    const color = ZONE_COLORS[info.category] ?? 0x94a3b8;
    const height = Math.max(1, info.height);

    const shape = new THREE.Shape();
    const points = geoRingToPoints3D(ring);
    points.forEach((point, index) => {
      // 注意这里写 (x, -z)：配合后续 rotateX(-90°) 还原世界 Z
      if (index === 0) shape.moveTo(point.x, -point.z);
      else shape.lineTo(point.x, -point.z);
    });

    const extrudeGeo = this.track(
      new THREE.ExtrudeGeometry(shape, { depth: height, bevelEnabled: false }),
    );
    extrudeGeo.rotateX(-Math.PI / 2);

    const bodyMat = this.track(
      new THREE.MeshStandardMaterial({
        color,
        transparent: true,
        opacity: 0.26,
        roughness: 0.55,
        metalness: 0.25,
        depthWrite: false, // 半透明体块不写深度，避免遮住内部堆场结构
      }),
    );
    const body = new THREE.Mesh(extrudeGeo, bodyMat);
    body.name = `Zone-${info.zoneId}`;
    body.userData.zoneId = info.zoneId;
    this.group.add(body);
    this.zonePickTargets.push(body);

    const edgesGeo = this.track(new THREE.EdgesGeometry(extrudeGeo, 30));
    const edgesMat = this.track(
      new THREE.LineBasicMaterial({ color, transparent: true, opacity: 0.95 }),
    );
    const edges = new THREE.LineSegments(edgesGeo, edgesMat);
    edges.name = `ZoneEdges-${info.zoneId}`;
    this.group.add(edges);

    this.buildNameplate(info, color, height);
  }

  /** 堆场分区：只画地面高亮边界框，内部留给 BIM 精细结构 */
  private buildYardBoundary(feature: GisZoneFeature, info: GisZoneInfo): void {
    const ring = feature.geometry?.coordinates?.[0] ?? [];
    const color = ZONE_COLORS.steel_yard;
    const points = geoRingToPoints3D(ring, 0.05);
    if (points.length >= 2) {
      const loopGeo = this.track(new THREE.BufferGeometry().setFromPoints(points));
      const loopMat = this.track(new THREE.LineBasicMaterial({ color }));
      const loop = new THREE.LineLoop(loopGeo, loopMat);
      loop.name = `YardBoundary-${info.zoneId}`;
      this.group.add(loop);
    }

    // 工业硬化混凝土地坪：承接龙门吊、立柱与钢板垛的真实落地阴影，并支持射线点击进入堆场
    const shape = new THREE.Shape();
    const flat = geoRingToPoints3D(ring);
    flat.forEach((point, index) => {
      if (index === 0) shape.moveTo(point.x, -point.z);
      else shape.lineTo(point.x, -point.z);
    });
    const fillGeo = this.track(new THREE.ShapeGeometry(shape));
    fillGeo.rotateX(-Math.PI / 2);
    const fillMat = this.track(
      new THREE.MeshStandardMaterial({
        color: 0x1b283d,
        roughness: 0.82,
        metalness: 0.08,
        side: THREE.DoubleSide,
      }),
    );
    const fill = new THREE.Mesh(fillGeo, fillMat);
    fill.position.y = 0.015;
    fill.receiveShadow = true;
    fill.name = `YardFill-${info.zoneId}`;
    fill.userData.zoneId = info.zoneId;
    this.group.add(fill);
    this.zonePickTargets.push(fill);
  }

  /** 顶部悬浮铭牌：Canvas 绘制文字 → CanvasTexture → Sprite（始终朝向相机） */
  private buildNameplate(info: GisZoneInfo, color: number, height: number): void {
    if (typeof document === 'undefined') return;

    const canvas = document.createElement('canvas');
    canvas.width = 512;
    canvas.height = 160;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    const cssColor = `#${color.toString(16).padStart(6, '0')}`;
    ctx.fillStyle = 'rgba(8, 15, 30, 0.86)';
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    ctx.strokeStyle = cssColor;
    ctx.lineWidth = 6;
    ctx.strokeRect(3, 3, canvas.width - 6, canvas.height - 6);

    ctx.fillStyle = '#e2e8f0';
    ctx.font = "bold 46px 'Microsoft YaHei', 'PingFang SC', sans-serif";
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(info.name, canvas.width / 2, 64);

    ctx.fillStyle = cssColor;
    ctx.font = "28px 'Consolas', 'Menlo', monospace";
    ctx.fillText(`${info.zoneId} · H=${height.toFixed(1)}m`, canvas.width / 2, 118);

    const texture = this.track(new THREE.CanvasTexture(canvas));
    texture.colorSpace = THREE.SRGBColorSpace;
    const spriteMat = this.track(
      new THREE.SpriteMaterial({ map: texture, transparent: true, depthWrite: false }),
    );
    const sprite = new THREE.Sprite(spriteMat);
    sprite.name = `ZoneNameplate-${info.zoneId}`;
    sprite.position.set(info.center.x, height + 9, info.center.z);
    // Sprite 尺寸按画布宽高比缩放，保持文字不变形
    sprite.scale.set(30, (30 * canvas.height) / canvas.width, 1);
    this.group.add(sprite);
  }
}