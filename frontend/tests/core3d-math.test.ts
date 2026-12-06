/**
 * core3d-math.test.ts —— 核心图形数学与宿主桥接单测
 *
 * 覆盖重点：
 * 1. 毫米 → 米换算
 * 2. 1x / 3x 厚度比例下同垛多层异厚钢板的 visualPosY 不穿模、不悬空
 * 3. GeoJSON 平面多边形中心点计算
 * 4. 三维欧氏距离与中点锚点
 * 5. HostBridge 浏览器降级与宿主双向通信
 */

import { describe, expect, it } from 'vitest';
import { HostBridge, type WebViewHostLike } from '../src/bridge/HostBridge';
import {
  LAYER_GAP_M,
  PILLOW_TOP_Y,
  computeVisualPosY,
  distance3D,
  geoRingCenter,
  midpoint3D,
  mmToM,
} from '../src/core3d/CoordTransform';
import { isFilterEmpty, matchesPlateFilter } from '../src/core3d/PlateInstancedLayer';
import type { PlateRenderItemDto, PlateStatus } from '../src/types/yard';

function makePlate(
  overrides: Partial<PlateRenderItemDto> & Pick<PlateRenderItemDto, 'plateId' | 'layerIndex' | 'thicknessMm'>,
): PlateRenderItemDto {
  return {
    plateNo: `P-${overrides.plateId}`,
    uniqNo: overrides.plateId,
    patNo: `MAT-${overrides.plateId}`,
    batchNo: `STEEL-${overrides.plateId}`,
    shipNo: 'H8001',
    blockNo: 'B101',
    grade: 'CCS-AH36',
    status: 'InStock' as PlateStatus,
    rawStatus: '在库',
    pileId: 'A-01-01',
    bay: 'A',
    area: '01',
    location: '01',
    lengthMm: 12000,
    widthMm: 2800,
    weightKg: 5275,
    weightTons: 5.275,
    posX: 22,
    posY: 0.16,
    posZ: 14,
    ...overrides,
  };
}

describe('PlateInstancedLayer 动态筛选', () => {
  const plate = makePlate({
    plateId: 'PL-202606-0001',
    uniqNo: 'UNI-202606-0001',
    patNo: 'MAT-AH36-12000',
    batchNo: 'ST-H8001-77',
    shipNo: 'H9001',
    grade: 'CCS-EH36',
    status: 'Pretreated',
    layerIndex: 1,
    thicknessMm: 20,
  });

  it('空筛选与纯空格关键词均视为不限', () => {
    expect(isFilterEmpty({})).toBe(true);
    expect(isFilterEmpty({ keyword: '   ' })).toBe(true);
    expect(isFilterEmpty({ keyword: 'UNI' })).toBe(false);
    expect(matchesPlateFilter(plate, {})).toBe(true);
    expect(matchesPlateFilter(plate, { keyword: '   ' })).toBe(true);
  });

  it('船号、钢级与状态按当前钢板真实值精确匹配', () => {
    expect(matchesPlateFilter(plate, { shipNo: 'H9001', grade: 'CCS-EH36', status: 'Pretreated' })).toBe(true);
    expect(matchesPlateFilter(plate, { shipNo: 'H8001' })).toBe(false);
    expect(matchesPlateFilter(plate, { grade: 'CCS-AH36' })).toBe(false);
    expect(matchesPlateFilter(plate, { status: 'InStock' })).toBe(false);
  });

  it('keyword 分别模糊匹配 uniqNo、batchNo、patNo', () => {
    expect(matchesPlateFilter(plate, { keyword: '202606-0001' })).toBe(true);
    expect(matchesPlateFilter(plate, { keyword: 'h8001-77' })).toBe(true);
    expect(matchesPlateFilter(plate, { keyword: 'ah36-12000' })).toBe(true);
  });

  it('keyword 忽略首尾空格与大小写，未命中时返回 false', () => {
    expect(matchesPlateFilter(plate, { keyword: '  uni-202606  ' })).toBe(true);
    expect(matchesPlateFilter(plate, { keyword: 'NOT-FOUND' })).toBe(false);
  });
});

/** 简易假宿主：记录 postMessage 载荷，并可手动派发 message 事件 */
class FakeWebViewHost implements WebViewHostLike {
  readonly posted: unknown[] = [];

  private readonly listeners = new Set<(event: { data: unknown }) => void>();

  postMessage(message: unknown): void {
    this.posted.push(message);
  }

  addEventListener(_type: 'message', listener: (event: { data: unknown }) => void): void {
    this.listeners.add(listener);
  }

  removeEventListener(_type: 'message', listener: (event: { data: unknown }) => void): void {
    this.listeners.delete(listener);
  }

  emit(data: unknown): void {
    for (const listener of [...this.listeners]) {
      listener({ data });
    }
  }

  get listenerCount(): number {
    return this.listeners.size;
  }
}

describe('CoordTransform 单位换算', () => {
  it('毫米转米：12000mm 钢板长度 = 12m，20mm 厚度 = 0.02m', () => {
    expect(mmToM(12000)).toBeCloseTo(12, 10);
    expect(mmToM(20)).toBeCloseTo(0.02, 10);
    expect(mmToM(0)).toBe(0);
  });
});

describe('CoordTransform 堆叠高度重算', () => {
  const pile = [
    makePlate({ plateId: 'PL-3', layerIndex: 3, thicknessMm: 12, posY: 0.36 }),
    makePlate({ plateId: 'PL-1', layerIndex: 1, thicknessMm: 20, posY: 0.16 }),
    makePlate({ plateId: 'PL-2', layerIndex: 2, thicknessMm: 30, posY: 0.2 }),
  ];

  it('scale = 1 时直接使用后端 posY', () => {
    const result = computeVisualPosY(pile, 1);
    expect(result.get('PL-1')).toBe(0.16);
    expect(result.get('PL-2')).toBe(0.2);
    expect(result.get('PL-3')).toBe(0.36);
  });

  it('scale = 3 时自枕木顶面累加，多层异厚钢板不穿模不悬空', () => {
    const result = computeVisualPosY(pile, 3);
    const t1 = mmToM(20) * 3;
    const t2 = mmToM(30) * 3;
    const t3 = mmToM(12) * 3;

    const y1 = result.get('PL-1') as number;
    const y2 = result.get('PL-2') as number;
    const y3 = result.get('PL-3') as number;

    // 首层底面恰好落在枕木顶面：既不悬空也不陷入枕木
    expect(y1 - t1 / 2).toBeCloseTo(PILLOW_TOP_Y, 10);
    // 相邻层之间恒有 0.006m 微缝：上层底面 - 下层顶面 = 微缝
    expect(y2 - t2 / 2 - (y1 + t1 / 2)).toBeCloseTo(LAYER_GAP_M, 10);
    expect(y3 - t3 / 2 - (y2 + t2 / 2)).toBeCloseTo(LAYER_GAP_M, 10);
    // 与输入顺序无关：按 layerIndex 升序累加
    expect(y1).toBeLessThan(y2);
    expect(y2).toBeLessThan(y3);
  });

  it('scale = 3 时不同垛位互不影响', () => {
    const plates = [
      makePlate({ plateId: 'A-1', pileId: 'A-01-01', layerIndex: 1, thicknessMm: 20 }),
      makePlate({ plateId: 'B-1', pileId: 'B-02-03', layerIndex: 1, thicknessMm: 50 }),
    ];
    const result = computeVisualPosY(plates, 3);
    expect(result.get('A-1')).toBeCloseTo(PILLOW_TOP_Y + mmToM(20) * 3 / 2, 10);
    expect(result.get('B-1')).toBeCloseTo(PILLOW_TOP_Y + mmToM(50) * 3 / 2, 10);
  });
});

describe('CoordTransform GeoJSON 多边形', () => {
  it('矩形堆场外环中心 = 包围盒中心', () => {
    const ring = [
      [0, 0],
      [240, 0],
      [240, 80],
      [0, 80],
      [0, 0],
    ];
    const center = geoRingCenter(ring);
    expect(center.x).toBeCloseTo(120, 6);
    expect(center.z).toBeCloseTo(40, 6);
  });

  it('L 形多边形中心按面积加权，退化输入回退包围盒中心', () => {
    const lShape = [
      [0, 0],
      [40, 0],
      [40, 10],
      [10, 10],
      [10, 40],
      [0, 40],
      [0, 0],
    ];
    const center = geoRingCenter(lShape);
    expect(center.x).toBeGreaterThan(0);
    expect(center.x).toBeLessThan(20);
    expect(center.z).toBeGreaterThan(0);
    expect(center.z).toBeLessThan(20);

    const degenerate = geoRingCenter([
      [0, 0],
      [10, 0],
    ]);
    expect(degenerate.x).toBeCloseTo(5, 6);
    expect(degenerate.z).toBeCloseTo(0, 6);
  });
});

describe('CoordTransform 三维测距', () => {
  it('三维欧氏距离与中点锚点', () => {
    const a = { x: 0, y: 0, z: 0 };
    const b = { x: 3, y: 4, z: 12 };
    expect(distance3D(a, b)).toBeCloseTo(13, 10);

    const mid = midpoint3D(a, b);
    expect(mid.x).toBeCloseTo(1.5, 10);
    expect(mid.y).toBeCloseTo(2, 10);
    expect(mid.z).toBeCloseTo(6, 10);
    expect(distance3D(a, mid)).toBeCloseTo(distance3D(mid, b), 10);
  });
});

describe('HostBridge 宿主桥接', () => {
  it('纯浏览器环境安全降级：不注册监听、发送不抛异常', () => {
    const bridge = new HostBridge();
    expect(bridge.isHostAvailable).toBe(false);
    expect(() => bridge.sendPlateSelected(makePlate({ plateId: 'PL-1', layerIndex: 1, thicknessMm: 20 }))).not.toThrow();
    expect(() => bridge.dispose()).not.toThrow();
  });

  it('宿主环境双向通信：发送 PLATE_SELECTED、接收 LOCATE_PLATE / APPLY_FILTER', () => {
    const host = new FakeWebViewHost();
    const located: string[] = [];
    const filters: unknown[] = [];
    const bridge = new HostBridge(
      {
        onLocatePlate: (plateId) => located.push(plateId),
        onApplyFilter: (filter) => filters.push(filter),
      },
      host,
    );

    expect(bridge.isHostAvailable).toBe(true);

    const plate = makePlate({ plateId: 'PL-202606-0001', layerIndex: 1, thicknessMm: 20 });
    bridge.sendPlateSelected(plate);
    expect(host.posted).toHaveLength(1);
    expect(host.posted[0]).toEqual({ type: 'PLATE_SELECTED', plate });

    host.emit({ type: 'LOCATE_PLATE', plateId: 'PL-202606-0001' });
    host.emit(JSON.stringify({ type: 'APPLY_FILTER', filter: { shipNo: 'H8002', status: 'InStock' } }));
    host.emit({ type: 'UNKNOWN', plateId: 'x' });
    host.emit('not-json');

    expect(located).toEqual(['PL-202606-0001']);
    expect(filters).toEqual([{ shipNo: 'H8002', status: 'InStock' }]);

    bridge.dispose();
    expect(host.listenerCount).toBe(0);
  });
});
