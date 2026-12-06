/**
 * CoordTransform.ts —— 纯数学与坐标换算工具类（无渲染状态，方便单测与学习）
 *
 * 【图形学原理速记（给 C# 开发者）】
 * 1. 单位统一：业务库用毫米（mm），三维引擎用米（m），1 unit = 1m。
 *    所有进入 GPU 的顶点坐标都必须是米，否则相机矩阵会被"放大 1000 倍"。
 * 2. 坐标系：Three.js 右手系，X 向东（跨间长）、Y 向上（堆叠高度）、Z 向南（跨度宽）。
 *    GeoJSON 是平面 [x, z] 坐标对，直接把第二个分量当 Z 用即可，无需经纬度投影。
 * 3. 堆叠高度：钢板的 posY 是"中心点高度"，中心 = 底面 + 厚度 / 2。
 *    3x 增强比例下必须从枕木顶面 baseY 自下而上重新累加，否则层与层会互相穿模或悬空。
 */

import * as THREE from 'three';
import type { PlateRenderItemDto } from '../types/yard';

/** 毫米 → 米 的换算系数 */
export const MM_TO_M = 0.001;

/** 枕木顶面高度（米）：所有钢板堆叠的基准面 */
export const PILLOW_TOP_Y = 0.12;

/** 同垛相邻两层钢板之间的微缝（米），避免渲染时上下表面 Z-fighting 闪烁 */
export const LAYER_GAP_M = 0.006;

/** 厚度视觉放大比例：1 = 真实比例；3 = 增强观察比例 */
export type ThicknessScale = 1 | 3;

/** 最简三维点结构（与 THREE.Vector3 兼容，便于纯数学单测） */
export interface Point3D {
  x: number;
  y: number;
  z: number;
}

/** 钢板米制尺寸 */
export interface PlateSizeMeters {
  lengthM: number;
  widthM: number;
  thicknessM: number;
}

/** 平面多边形包围盒 */
export interface PlanarBounds {
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
}

/** 毫米转米 */
export function mmToM(mm: number): number {
  return mm * MM_TO_M;
}

/** 钢板毫米尺寸 → 米制尺寸（长沿 X、宽沿 Z、厚沿 Y） */
export function plateSizeMeters(
  plate: Pick<PlateRenderItemDto, 'lengthMm' | 'widthMm' | 'thicknessMm'>,
): PlateSizeMeters {
  return {
    lengthM: mmToM(plate.lengthMm),
    widthM: mmToM(plate.widthMm),
    thicknessM: mmToM(plate.thicknessMm),
  };
}

/**
 * GeoJSON 平面多边形外环 [[x, z], ...] → Three.js 三维点集（默认落在地面 Y=0）。
 * 图形学要点：GIS 平面坐标的第二分量是"向南为正"，与 Three.js 的 Z 轴同向，可直接映射。
 */
export function geoRingToPoints3D(ring: number[][], y = 0): THREE.Vector3[] {
  const points: THREE.Vector3[] = [];
  for (const coord of ring) {
    if (!Array.isArray(coord) || coord.length < 2) continue;
    points.push(new THREE.Vector3(Number(coord[0]), y, Number(coord[1])));
  }
  return points;
}

/** 计算平面多边形外环的包围盒（用于生成底板、铭牌定位、相机取景） */
export function geoRingBounds(ring: number[][]): PlanarBounds {
  let minX = Number.POSITIVE_INFINITY;
  let maxX = Number.NEGATIVE_INFINITY;
  let minZ = Number.POSITIVE_INFINITY;
  let maxZ = Number.NEGATIVE_INFINITY;
  for (const coord of ring) {
    if (!Array.isArray(coord) || coord.length < 2) continue;
    const x = Number(coord[0]);
    const z = Number(coord[1]);
    if (!Number.isFinite(x) || !Number.isFinite(z)) continue;
    minX = Math.min(minX, x);
    maxX = Math.max(maxX, x);
    minZ = Math.min(minZ, z);
    maxZ = Math.max(maxZ, z);
  }
  if (!Number.isFinite(minX)) {
    return { minX: 0, maxX: 0, minZ: 0, maxZ: 0 };
  }
  return { minX, maxX, minZ, maxZ };
}

/**
 * 计算平面多边形外环的中心点（面积加权质心）。
 * 原理：鞋带公式（Shoelace）求面积 A 与一阶矩，质心 = 矩 / 面积；
 * 退化多边形（面积为 0，例如只给了两个点）时回退到包围盒中心，保证永不返回 NaN。
 */
export function geoRingCenter(ring: number[][]): { x: number; z: number } {
  const pts = geoRingToPoints3D(ring);
  if (pts.length === 0) return { x: 0, z: 0 };

  let twiceArea = 0;
  let momentX = 0;
  let momentZ = 0;
  for (let i = 0; i < pts.length; i++) {
    const current = pts[i];
    const next = pts[(i + 1) % pts.length];
    const cross = current.x * next.z - next.x * current.z;
    twiceArea += cross;
    momentX += (current.x + next.x) * cross;
    momentZ += (current.z + next.z) * cross;
  }

  if (Math.abs(twiceArea) < 1e-9) {
    const bounds = geoRingBounds(ring);
    return {
      x: (bounds.minX + bounds.maxX) / 2,
      z: (bounds.minZ + bounds.maxZ) / 2,
    };
  }

  return {
    x: momentX / (3 * twiceArea),
    z: momentZ / (3 * twiceArea),
  };
}

/**
 * 按厚度视觉比例重算每张钢板的视觉中心高度 visualPosY（纯函数）。
 *
 * - scale = 1：直接使用后端给出的 1x 比例中心高度 posY（与数据库保持一致）。
 * - scale = 3：以枕木顶面 baseY = 0.12m 为基准，按同垛 layerIndex 升序自下而上累加
 *   放大后的厚度（thicknessMm * 0.001 * scale）与微缝（0.006m）。
 *   第 k 层中心高度 = 下方所有层厚度与微缝之和 + 本层厚度 / 2，
 *   因此相邻两层之间恒有 0.006m 间隙：既不穿模也不悬空。
 *
 * @param plates 待计算的钢板（可跨多个垛，内部按 pileId 分组）
 * @param scale 厚度视觉比例
 * @returns plateId → visualPosY 的映射
 */
export function computeVisualPosY(
  plates: readonly PlateRenderItemDto[],
  scale: ThicknessScale,
): Map<string, number> {
  const result = new Map<string, number>();

  if (scale === 1) {
    for (const plate of plates) {
      result.set(plate.plateId, plate.posY);
    }
    return result;
  }

  const byPile = new Map<string, PlateRenderItemDto[]>();
  for (const plate of plates) {
    const list = byPile.get(plate.pileId);
    if (list) {
      list.push(plate);
    } else {
      byPile.set(plate.pileId, [plate]);
    }
  }

  for (const pilePlates of byPile.values()) {
    const sorted = [...pilePlates].sort(
      (a, b) => a.layerIndex - b.layerIndex || a.plateId.localeCompare(b.plateId),
    );
    let cursorY = PILLOW_TOP_Y;
    for (const plate of sorted) {
      const thicknessM = mmToM(plate.thicknessMm) * scale;
      result.set(plate.plateId, cursorY + thicknessM / 2);
      cursorY += thicknessM + LAYER_GAP_M;
    }
  }

  return result;
}

/** 三维欧氏距离：|a - b| = sqrt(dx² + dy² + dz²) */
export function distance3D(a: Point3D, b: Point3D): number {
  const dx = a.x - b.x;
  const dy = a.y - b.y;
  const dz = a.z - b.z;
  return Math.sqrt(dx * dx + dy * dy + dz * dz);
}

/** 两点中点锚点（测距标签、相机观察点常用） */
export function midpoint3D(a: Point3D, b: Point3D): THREE.Vector3 {
  return new THREE.Vector3((a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2);
}