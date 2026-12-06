/**
 * GisShipyardLayer.ts —— 船厂 GIS 底图层（仅负责自适应地面与网格）
 *
 * 【为什么不再渲染车间体块】
 * 真实堆场接入后，GeoJSON 里的车间/码头分区只是演示用的模拟位置，没有真实坐标数据，
 * 画出来的体块、标签、堆场外框、水面与道路都会和真实跨区重叠，属于“虚假位置标记”。
 * 因此本图层只保留干净的自适应深色工业地面（GisGround）与自适应步长网格（GisGroundGrid），
 * loadZones 依旧保留签名（供接口兼容与相机取景读取范围），但不再生成任何几何体。
 *
 * 【图形学原理：为什么地面与网格要按包围盒并集重建】
 * 超长条带或 L 型堆场会远超演示范围，若地面仍按旧范围生成，远处跨区就会“悬空”在地面之外。
 * 取 GIS 范围与真实跨间范围的并集后重建底板，所有垛位都稳稳落在同一块地面上。
 *
 * 【图形学原理：网格步长为什么要自适应】
 * 网格线数量与范围成正比；范围上千米时仍用 10m 一格，几十万条线会挤在一起互相发糊，
 * 摩尔纹还会让远处地面闪烁。所以范围越大格子越疏（10m / 20m / 50m）。
 */

import * as THREE from 'three';
import type { GisFeatureCollection, GisZoneCategory } from '../types/yard';
import { geoRingBounds, geoRingCenter, type PlanarBounds } from './CoordTransform';

/** 分区运行时信息（相机取景与范围计算用；不再用于渲染任何几何体） */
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

  /** 可被射线命中的分区对象：不再渲染任何分区几何体，始终为空（保留接口兼容） */
  private readonly zonePickTargets: THREE.Object3D[] = [];

  private onZoneClicked: ZoneClickCallback | null = null;

  /** GIS 分区自身的内容范围（syncBounds 取并集的基准） */
  private gisBounds: PlanarBounds | null = null;

  /** 外部（真实堆场跨间）传入的包围盒，与 GIS 范围取并集后重建环境 */
  private externalBounds: PlanarBounds | null = null;

  /** 环境对象（地面/网格）与其资源：syncBounds 重建时整体移除并释放 */
  private readonly envObjects: THREE.Object3D[] = [];

  private readonly envDisposables: Array<{ dispose(): void }> = [];

  constructor(onZoneClicked?: ZoneClickCallback) {
    this.group.name = 'GisShipyardLayer';
    this.onZoneClicked = onZoneClicked ?? null;
  }

  /** 注册分区点击回调（保留接口兼容；本图层不再渲染可点击的分区几何体） */
  setZoneClickCallback(callback: ZoneClickCallback | null): void {
    this.onZoneClicked = callback;
  }

  /**
   * 解析 GeoJSON 分区集合：只记录各分区的范围信息，不生成任何体块/标签/水面/道路。
   * 保留方法签名以兼容既有调用方（相机取景仍需要 GIS 分区范围）。
   */
  loadZones(geojson: GisFeatureCollection): void {
    this.clearZones();

    const features = geojson?.features ?? [];
    let minX = Number.POSITIVE_INFINITY;
    let maxX = Number.NEGATIVE_INFINITY;
    let minZ = Number.POSITIVE_INFINITY;
    let maxZ = Number.NEGATIVE_INFINITY;

    for (const feature of features) {
      const ring = feature.geometry?.coordinates?.[0] ?? [];
      const bounds = geoRingBounds(ring);
      minX = Math.min(minX, bounds.minX);
      maxX = Math.max(maxX, bounds.maxX);
      minZ = Math.min(minZ, bounds.minZ);
      maxZ = Math.max(maxZ, bounds.maxZ);

      const info: GisZoneInfo = {
        zoneId: feature.properties?.zoneId ?? 'UNKNOWN',
        name: feature.properties?.name ?? '未命名分区',
        category: feature.properties?.category ?? 'steel_yard',
        height: Number(feature.properties?.height ?? 0),
        bounds,
        center: geoRingCenter(ring),
      };
      this.zones.set(info.zoneId, info);
    }

    // 内容范围为空时给出保底范围，保证地面/网格始终存在
    if (!Number.isFinite(minX)) {
      minX = 0;
      maxX = 240;
      minZ = 0;
      maxZ = 80;
    }

    this.gisBounds = { minX, maxX, minZ, maxZ };
    this.rebuildEnvironment();
  }

  /**
   * 外部真实堆场包围盒同步：与现有 GIS 分区范围取并集后重建地面与网格。
   */
  syncBounds(bounds: PlanarBounds): void {
    if (
      !Number.isFinite(bounds.minX) ||
      !Number.isFinite(bounds.maxX) ||
      !Number.isFinite(bounds.minZ) ||
      !Number.isFinite(bounds.maxZ)
    ) {
      return;
    }
    this.externalBounds = {
      minX: bounds.minX,
      maxX: bounds.maxX,
      minZ: bounds.minZ,
      maxZ: bounds.maxZ,
    };
    this.rebuildEnvironment();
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

  /** 可被射线命中的分区对象：本图层不再渲染分区几何体，返回空数组 */
  getZonePickTargets(): THREE.Object3D[] {
    return this.zonePickTargets;
  }

  /** 射线拾取分区：不再渲染分区几何体，恒返回 null（保留接口兼容） */
  pickZone(_raycaster: THREE.Raycaster): GisZoneInfo | null {
    return null;
  }

  /** 从命中对象反查分区信息（保留接口兼容） */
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
    this.clearEnvironment();
  }

  /** 环境类资源单独记账：重建环境时整体释放 */
  private trackEnv<T extends { dispose(): void }>(resource: T): T {
    this.envDisposables.push(resource);
    return resource;
  }

  private addEnv<T extends THREE.Object3D>(object: T): T {
    this.envObjects.push(object);
    this.group.add(object);
    return object;
  }

  private clearEnvironment(): void {
    for (const object of this.envObjects) {
      this.group.remove(object);
    }
    this.envObjects.length = 0;
    for (const item of this.envDisposables) {
      item.dispose();
    }
    this.envDisposables.length = 0;
  }

  /** 按 GIS 范围与外部真实堆场范围的并集重建地面与网格 */
  private rebuildEnvironment(): void {
    this.clearEnvironment();

    const gis = this.gisBounds;
    const external = this.externalBounds;
    if (!gis && !external) return;

    const bounds: PlanarBounds = gis && external
      ? {
          minX: Math.min(gis.minX, external.minX),
          maxX: Math.max(gis.maxX, external.maxX),
          minZ: Math.min(gis.minZ, external.minZ),
          maxZ: Math.max(gis.maxZ, external.maxZ),
        }
      : (gis ?? external) as PlanarBounds;

    this.buildGround(bounds.minX, bounds.maxX, bounds.minZ, bounds.maxZ);
  }

  /** 深色工业地面 + 自适应步长网格（真实堆场的唯一落脚面） */
  private buildGround(minX: number, maxX: number, minZ: number, maxZ: number): void {
    const margin = 220;
    const widthX = maxX - minX + margin * 2;
    const widthZ = maxZ - minZ + margin * 2;
    const centerX = (minX + maxX) / 2;
    const centerZ = (minZ + maxZ) / 2;

    const groundGeo = this.trackEnv(new THREE.PlaneGeometry(widthX, widthZ));
    groundGeo.rotateX(-Math.PI / 2);
    const groundMat = this.trackEnv(
      new THREE.MeshStandardMaterial({ color: 0x111c2d, roughness: 0.88, metalness: 0.08 }),
    );
    const ground = new THREE.Mesh(groundGeo, groundMat);
    ground.position.set(centerX, -0.02, centerZ);
    ground.receiveShadow = true;
    ground.name = 'GisGround';
    this.addEnv(ground);

    // 网格线：默认 10m 一格；范围过大时自动放大格子间距（20m / 50m）
    const size = Math.max(widthX, widthZ);
    const step = size > 3000 ? 50 : size > 1500 ? 20 : 10;
    const divisions = Math.max(10, Math.round(size / step));
    const grid = new THREE.GridHelper(size, divisions, 0x1e293b, 0x111c2e);
    grid.position.set(centerX, 0.01, centerZ);
    grid.name = 'GisGroundGrid';
    this.trackEnv(grid.geometry);
    const gridMaterials = Array.isArray(grid.material) ? grid.material : [grid.material];
    for (const material of gridMaterials) {
      this.trackEnv(material);
    }
    this.addEnv(grid);
  }
}