import type {
  ApiResult,
  BayDto,
  GisFeatureCollection,
  MoveHistoryItemDto,
  MovePlateRequestDto,
  MovePlateResultDto,
  PlateDetailDto,
  PlateFilterCriteria,
  PlateRenderItemDto,
  PlateStatus,
  SyncVersionDto,
  YardKpiDto,
} from '../types/yard';

export type DatasetSize = 2000 | 10000;
export type DataSource = 'online' | 'offline';

export interface YardApiResponse<T> {
  data: T;
  source: DataSource;
  error?: string;
}

export interface OfflineYardDataset {
  gisZones: GisFeatureCollection;
  bays: BayDto[];
  plates: PlateRenderItemDto[];
  kpi: YardKpiDto;
}

const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? '/api';
const REQUEST_TIMEOUT_MS = 12_000;
const MOCK_PLATE_COUNTS: Record<DatasetSize, number> = {
  2000: 240,
  10000: 600,
};

const offlineDatasetCache = new Map<DatasetSize, OfflineYardDataset>();
const offlineMoveHistory = new Map<string, MoveHistoryItemDto[]>();
let offlineVersion = 1;

/** HTTP 非 2xx：保留状态码，移垛接口据此区分“业务拒绝”和“服务不可达” */
class HttpResponseError extends Error {
  constructor(readonly status: number, message: string) {
    super(message);
    this.name = 'HttpResponseError';
  }
}

/** ApiResult.code 非 200 的业务错误 */
class ApiBusinessError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'ApiBusinessError';
  }
}

function buildUrl(path: string, params?: URLSearchParams): string {
  const query = params?.toString();
  return `${API_BASE_URL}${path}${query ? `?${query}` : ''}`;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function toErrorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

interface RequestJsonOptions {
  method?: 'GET' | 'POST';
  body?: unknown;
}

async function requestJson(
  path: string,
  params?: URLSearchParams,
  options: RequestJsonOptions = {},
): Promise<unknown> {
  const controller = new AbortController();
  const timeoutId = globalThis.setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS);

  try {
    const response = await fetch(buildUrl(path, params), {
      method: options.method ?? 'GET',
      headers: {
        Accept: 'application/json',
        ...(options.body === undefined ? {} : { 'Content-Type': 'application/json' }),
      },
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      cache: 'no-store',
      credentials: 'same-origin',
      signal: controller.signal,
    });

    if (!response.ok) {
      let message = `HTTP ${response.status} ${response.statusText}`.trim();
      try {
        const errorPayload = await response.json();
        if (isRecord(errorPayload) && typeof errorPayload.message === 'string' && errorPayload.message) {
          message = errorPayload.message;
        }
      } catch {
        // 响应体不是 JSON 时保留 HTTP 状态信息
      }
      throw new HttpResponseError(response.status, message);
    }

    return await response.json();
  } catch (error) {
    if (error instanceof Error && error.name === 'AbortError') {
      throw new Error(`请求超时（${REQUEST_TIMEOUT_MS}ms）`);
    }
    throw error;
  } finally {
    globalThis.clearTimeout(timeoutId);
  }
}

function parseApiResult<T>(payload: unknown, endpoint: string): T {
  if (!isRecord(payload)) {
    throw new Error(`${endpoint} 返回了无效 JSON`);
  }

  const result = payload as unknown as ApiResult<T>;
  if (result.code !== 200) {
    throw new ApiBusinessError(result.message ?? `${endpoint} 返回业务码 ${String(result.code)}`);
  }
  if (result.data === undefined || result.data === null) {
    throw new Error(`${endpoint} 未返回 data`);
  }

  return result.data;
}

function parseGisFeatureCollection(payload: unknown): GisFeatureCollection {
  if (!isRecord(payload) || payload.type !== 'FeatureCollection' || !Array.isArray(payload.features)) {
    throw new Error('GIS 分区接口返回了无效 GeoJSON');
  }
  return payload as unknown as GisFeatureCollection;
}

async function requestWithFallback<T>(
  path: string,
  parse: (payload: unknown) => T,
  fallback: () => T,
  params?: URLSearchParams,
): Promise<YardApiResponse<T>> {
  try {
    const payload = await requestJson(path, params);
    return { data: parse(payload), source: 'online' };
  } catch (error) {
    return { data: fallback(), source: 'offline', error: toErrorMessage(error) };
  }
}

function createRandom(seed: number): () => number {
  let state = seed >>> 0;
  return () => {
    state = (Math.imul(state, 1_664_525) + 1_013_904_223) >>> 0;
    return state / 4_294_967_296;
  };
}

function pick<T>(items: readonly T[], random: () => number): T {
  return items[Math.floor(random() * items.length)] as T;
}

function round(value: number, digits: number): number {
  const factor = 10 ** digits;
  return Math.round(value * factor) / factor;
}

function hashText(value: string): number {
  let hash = 2_166_136_261;
  for (const character of value) {
    hash ^= character.charCodeAt(0);
    hash = Math.imul(hash, 16_777_619);
  }
  return hash >>> 0;
}

function createGisZones(): GisFeatureCollection {
  const polygon = (coordinates: number[][]): GisFeatureCollection['features'][number]['geometry'] => ({
    type: 'Polygon',
    coordinates: [coordinates],
  });

  return {
    type: 'FeatureCollection',
    features: [
      {
        type: 'Feature',
        properties: {
          zoneId: 'ZONE-QUAY-01',
          name: '舾装与卸船码头',
          category: 'quayside',
          height: 4,
          interactive: true,
          description: '钢板卸船与舾装作业岸线',
        },
        geometry: polygon([[0, -50], [240, -50], [240, -10], [0, -10], [0, -50]]),
      },
      {
        type: 'Feature',
        properties: {
          zoneId: 'ZONE-YARD-A',
          name: '一号智能钢板堆场',
          category: 'steel_yard',
          height: 18.5,
          interactive: true,
          description: 'GIS 分区点击后飞入 BIM 堆场内部',
        },
        geometry: polygon([[0, 0], [240, 0], [240, 80], [0, 80], [0, 0]]),
      },
      {
        type: 'Feature',
        properties: {
          zoneId: 'ZONE-PRETREAT-01',
          name: '钢板抛丸预处理车间',
          category: 'pretreatment',
          height: 16,
          interactive: true,
        },
        geometry: polygon([[250, 0], [330, 0], [330, 40], [250, 40], [250, 0]]),
      },
      {
        type: 'Feature',
        properties: {
          zoneId: 'ZONE-CUTTING-01',
          name: '数控等离子切割车间',
          category: 'cutting_shop',
          height: 15,
          interactive: true,
        },
        geometry: polygon([[250, 45], [330, 45], [330, 85], [250, 85], [250, 45]]),
      },
      {
        type: 'Feature',
        properties: {
          zoneId: 'ZONE-BLOCK-01',
          name: '平面分段装焊车间',
          category: 'block_shop',
          height: 22,
          interactive: true,
        },
        geometry: polygon([[0, 90], [240, 90], [240, 150], [0, 150], [0, 90]]),
      },
    ],
  };
}

function createBays(): BayDto[] {
  const bayDefinitions = [
    { bayId: 'BAY-01', name: 'A跨（中厚板区）', bay: 'A', originX: 10, originZ: 8 },
    { bayId: 'BAY-02', name: 'B跨（预处理缓冲跨）', bay: 'B', originX: 10, originZ: 46 },
  ];

  return bayDefinitions.map((definition) => {
    const piles = [];
    for (let row = 1; row <= 4; row += 1) {
      for (let col = 1; col <= 15; col += 1) {
        const area = String(row).padStart(2, '0');
        const location = String(col).padStart(2, '0');
        piles.push({
          pileId: `${definition.bay}-${area}-${location}`,
          bayId: definition.bayId,
          bay: definition.bay,
          area,
          location,
          layoutType: '库存区',
          yardName: '演示钢材堆场',
          row,
          col,
          centerX: definition.originX + 7 + (col - 1) * 14,
          centerZ: definition.originZ + 4.5 + (row - 1) * 7,
          maxLayers: 18,
          currentLayers: 0,
        });
      }
    }

    return {
      bayId: definition.bayId,
      name: definition.name,
      yardName: '演示钢材堆场',
      originX: definition.originX,
      originZ: definition.originZ,
      lengthX: 220,
      widthZ: 30,
      craneSpanZ: 32,
      craneRailHeightY: 14,
      craneRestX: 120,
      piles,
    };
  });
}

function pickStatus(random: () => number): PlateStatus {
  const value = random();
  if (value < 0.12) return 'PendingInspect';
  if (value < 0.52) return 'InStock';
  if (value < 0.74) return 'Pretreated';
  if (value < 0.92) return 'ReservedWO';
  return 'Remnant';
}

const RAW_STATUS_BY_STATUS: Record<PlateStatus, string> = {
  PendingInspect: '待检',
  InStock: '在库',
  Pretreated: '预处理',
  ReservedWO: '工单锁定',
  Remnant: '余料',
};

function createOfflineDataset(datasetSize: DatasetSize): OfflineYardDataset {
  const random = createRandom(datasetSize * 31 + 7);
  const bays = createBays();
  const piles = bays.flatMap((bay) => bay.piles);
  const activePileCount = Math.floor(piles.length * 0.86);
  const pileCapacities = piles.map(() => 4 + Math.floor(random() * 9));
  const targetLayers = piles.map(() => 0);
  const plateCount = MOCK_PLATE_COUNTS[datasetSize];
  const startPile = Math.floor(random() * activePileCount);

  for (let index = 0; index < plateCount; index += 1) {
    let pileIndex = (startPile + index) % activePileCount;
    while (targetLayers[pileIndex] >= pileCapacities[pileIndex]) {
      pileIndex = (pileIndex + 1) % activePileCount;
    }
    targetLayers[pileIndex] += 1;
  }

  const shipNumbers = ['H8001', 'H8002', 'H8003', 'H8004'] as const;
  const grades = ['CCS-A', 'CCS-B', 'CCS-AH36', 'CCS-DH36', 'CCS-EH36'] as const;
  const lengths = [8_000, 9_000, 10_000, 12_000] as const;
  const widths = [2_200, 2_500, 2_800, 3_000] as const;
  const thicknesses = [8, 10, 12, 16, 20, 25, 30, 40] as const;
  const plates: PlateRenderItemDto[] = [];
  let sequence = 1;

  piles.forEach((pile, pileIndex) => {
    pile.currentLayers = targetLayers[pileIndex];
    let cursorY = 0;

    for (let layerIndex = 1; layerIndex <= pile.currentLayers; layerIndex += 1) {
      const shipNo = pick(shipNumbers, random);
      const grade = pick(grades, random);
      const lengthMm = pick(lengths, random);
      const widthMm = pick(widths, random);
      const thicknessMm = pick(thicknesses, random);
      const thicknessMeters = thicknessMm / 1_000;
      const weightTons = round((lengthMm * widthMm * thicknessMm * 7.85) / 1_000_000_000, 3);
      const uniqNo = `U${datasetSize}-${String(sequence).padStart(5, '0')}`;
      const status = pickStatus(random);
      const [clscd, itqlt] = grade.split('-');
      cursorY += thicknessMeters / 2;

      plates.push({
        plateId: uniqNo,
        plateNo: uniqNo,
        uniqNo,
        patNo: `MAT-${shipNo}-${String(sequence).padStart(5, '0')}`,
        batchNo: `ST-${String(10_000 + sequence).slice(-5)}`,
        shipNo,
        blockNo: `B${100 + Math.floor(random() * 80)}`,
        grade,
        clscd,
        itqlt,
        status,
        rawStatus: RAW_STATUS_BY_STATUS[status],
        plateType: status === 'Remnant' ? '余料' : '整板',
        isUrgent: status === 'ReservedWO',
        pileId: pile.pileId,
        bay: pile.bay,
        area: pile.area,
        location: pile.location,
        layerIndex,
        lengthMm,
        widthMm,
        thicknessMm,
        weightKg: round(weightTons * 1_000, 3),
        weightTons,
        posX: pile.centerX,
        posY: round(cursorY, 4),
        posZ: pile.centerZ,
      });

      cursorY += thicknessMeters / 2 + 0.02;
      sequence += 1;
    }
  });

  const byStatus: Record<PlateStatus, number> = {
    PendingInspect: 0,
    InStock: 0,
    Pretreated: 0,
    ReservedWO: 0,
    Remnant: 0,
  };
  plates.forEach((plate) => {
    byStatus[plate.status] += 1;
  });

  const byShip = shipNumbers.map((shipNo) => {
    const shipPlates = plates.filter((plate) => plate.shipNo === shipNo);
    return {
      shipNo,
      shipName: `${shipNo} 演示船`,
      count: shipPlates.length,
      weightTons: round(shipPlates.reduce((sum, plate) => sum + plate.weightTons, 0), 3),
    };
  });
  const occupiedPiles = piles.filter((pile) => pile.currentLayers > 0).length;
  const totalWeightTons = round(plates.reduce((sum, plate) => sum + plate.weightTons, 0), 3);

  return {
    gisZones: createGisZones(),
    bays,
    plates,
    kpi: {
      datasetSize,
      totalPlates: plates.length,
      totalWeightTons,
      totalPiles: piles.length,
      occupiedPiles,
      pileOccupancyRate: round((occupiedPiles / piles.length) * 100, 1),
      byStatus,
      byShip,
      todayFlow: {
        preStockIn: Math.round(plateCount * 0.043),
        pretreated: Math.round(plateCount * 0.031),
        outboundCutting: Math.round(plateCount * 0.018),
        remnantReturn: Math.round(plateCount * 0.006),
      },
    },
  };
}

function matchesOfflineFilter(plate: PlateRenderItemDto, filter: PlateFilterCriteria): boolean {
  if (filter.shipNo && plate.shipNo !== filter.shipNo) return false;
  if (filter.grade && plate.grade !== filter.grade) return false;
  if (filter.status && plate.status !== filter.status) return false;
  const keyword = filter.keyword?.trim().toLowerCase();
  if (keyword) {
    const identifiers = [plate.uniqNo, plate.batchNo, plate.patNo];
    if (!identifiers.some((value) => value?.toLowerCase().includes(keyword))) return false;
  }
  return true;
}

function filterOfflinePlates(
  plates: PlateRenderItemDto[],
  filter: PlateFilterCriteria,
): PlateRenderItemDto[] {
  return plates.filter((plate) => matchesOfflineFilter(plate, filter));
}

/** 离线移垛后按当前堆位与钢板集合重算 KPI，保证顶部态势栏与三维场景一致 */
function recalculateOfflineKpi(dataset: OfflineYardDataset, datasetSize: DatasetSize): void {
  const piles = dataset.bays.flatMap((bay) => bay.piles);
  const byStatus: Record<PlateStatus, number> = {
    PendingInspect: 0,
    InStock: 0,
    Pretreated: 0,
    ReservedWO: 0,
    Remnant: 0,
  };
  dataset.plates.forEach((plate) => {
    byStatus[plate.status] += 1;
  });

  const shipNumbers = [...new Set(dataset.plates.map((plate) => plate.shipNo))].sort();
  const byShip = shipNumbers.map((shipNo) => {
    const shipPlates = dataset.plates.filter((plate) => plate.shipNo === shipNo);
    return {
      shipNo,
      shipName: `${shipNo} 演示船`,
      count: shipPlates.length,
      weightTons: round(shipPlates.reduce((sum, plate) => sum + plate.weightTons, 0), 3),
    };
  });
  const occupiedPiles = piles.filter((pile) => pile.currentLayers > 0).length;

  dataset.kpi = {
    ...dataset.kpi,
    datasetSize,
    totalPlates: dataset.plates.length,
    totalWeightTons: round(dataset.plates.reduce((sum, plate) => sum + plate.weightTons, 0), 3),
    totalPiles: piles.length,
    occupiedPiles,
    pileOccupancyRate: round((occupiedPiles / piles.length) * 100, 1),
    byStatus,
    byShip,
  };
}

/** 按层号重排一个堆位，并把每张板重新落到枕木上方的正确高度 */
function applyPileStack(pile: BayDto['piles'][number], stack: PlateRenderItemDto[]): void {
  let cursorY = 0;
  stack.forEach((plate, index) => {
    const thicknessMeters = plate.thicknessMm / 1_000;
    cursorY += thicknessMeters / 2;
    plate.pileId = pile.pileId;
    plate.bay = pile.bay;
    plate.area = pile.area;
    plate.location = pile.location;
    plate.layerIndex = index + 1;
    plate.posX = pile.centerX;
    plate.posY = round(cursorY, 4);
    plate.posZ = pile.centerZ;
    cursorY += thicknessMeters / 2 + 0.02;
  });
  pile.currentLayers = stack.length;
}

function formatPosition(pile: BayDto['piles'][number], layer: number): string {
  return `${pile.bay}-${pile.area}-${pile.location}(第${layer}层)`;
}

/** 浏览器离线模式下的本地移垛：更新堆位层号、坐标、KPI 与 HistoryMove 履历 */
function moveOfflinePlate(plateId: string, payload: MovePlateRequestDto): MovePlateResultDto {
  let result: MovePlateResultDto | null = null;

  for (const [datasetSize, dataset] of offlineDatasetCache) {
    const plate = dataset.plates.find((item) => item.plateId === plateId || item.uniqNo === plateId);
    if (!plate) continue;

    const piles = dataset.bays.flatMap((bay) => bay.piles);
    const sourcePile = piles.find((pile) => pile.pileId === plate.pileId);
    const targetPile = piles.find((pile) => (
      payload.targetPileId
        ? pile.pileId === payload.targetPileId
        : pile.bay === payload.toBay && pile.area === payload.toArea && pile.location === payload.toLocation
    ));
    if (!sourcePile || !targetPile) throw new Error('目标堆位不存在');
    if (sourcePile !== targetPile && targetPile.currentLayers >= targetPile.maxLayers) {
      throw new Error('目标堆位已达到最大层数');
    }

    const fromLayer = plate.layerIndex;
    const fromPosition = formatPosition(sourcePile, fromLayer);
    const remainingSourceStack = dataset.plates
      .filter((item) => item.pileId === sourcePile.pileId && item !== plate)
      .sort((left, right) => left.layerIndex - right.layerIndex);
    const targetStack = sourcePile === targetPile
      ? [...remainingSourceStack, plate]
      : [
          ...dataset.plates
            .filter((item) => item.pileId === targetPile.pileId)
            .sort((left, right) => left.layerIndex - right.layerIndex),
          plate,
        ];

    if (sourcePile !== targetPile) applyPileStack(sourcePile, remainingSourceStack);
    applyPileStack(targetPile, targetStack);

    const historyItem: MoveHistoryItemDto = {
      id: `MOVE-${Date.now()}-${offlineVersion}`,
      uniqNo: plate.uniqNo,
      operateTime: new Date().toISOString(),
      moveUser: payload.operatorName ?? '三维调度员',
      programType: 'SteelYard-3D Web',
      fromBay: sourcePile.bay,
      fromArea: sourcePile.area,
      fromLocation: sourcePile.location,
      fromLayer,
      toBay: targetPile.bay,
      toArea: targetPile.area,
      toLocation: targetPile.location,
      toLayer: plate.layerIndex,
      remark: payload.remark ?? '',
    };
    offlineMoveHistory.set(plate.plateId, [...(offlineMoveHistory.get(plate.plateId) ?? []), historyItem]);
    recalculateOfflineKpi(dataset, datasetSize);

    result ??= {
      success: true,
      message: '离线演示移垛成功',
      uniqNo: plate.uniqNo,
      fromPosition,
      toPosition: formatPosition(targetPile, plate.layerIndex),
      toLayer: plate.layerIndex,
    };
  }

  if (result) {
    offlineVersion += 1;
    return result;
  }

  throw new Error(`离线数据中不存在钢板 ${plateId}`);
}

function createOfflineSyncVersion(): SyncVersionDto {
  const plateCount = [...offlineDatasetCache.values()].reduce(
    (sum, dataset) => sum + dataset.plates.length,
    0,
  );
  return {
    provider: 'DemoSqlite',
    allowWriteBack: true,
    autoSyncIntervalSeconds: 3,
    databaseSummary: '浏览器本地模拟数据',
    versionToken: `offline-${offlineVersion}`,
    plateCount,
    serverTime: new Date().toISOString(),
  };
}

export function getOfflineYardDataset(datasetSize: DatasetSize): OfflineYardDataset {
  const cached = offlineDatasetCache.get(datasetSize);
  if (cached) return cached;

  const dataset = createOfflineDataset(datasetSize);
  offlineDatasetCache.set(datasetSize, dataset);
  return dataset;
}

function createOfflinePlateDetail(plate: PlateRenderItemDto): PlateDetailDto {
  const random = createRandom(hashText(plate.plateId));
  const day = 1 + Math.floor(random() * 28);
  const hour = 8 + Math.floor(random() * 10);
  const minute = Math.floor(random() * 60);
  const stockInTime = `2026-06-${String(day).padStart(2, '0')}T${String(hour).padStart(2, '0')}:${String(minute).padStart(2, '0')}:00Z`;
  const hasPretreatment = ['Pretreated', 'ReservedWO', 'Remnant'].includes(plate.status);
  const pretreatTime = hasPretreatment
    ? `2026-06-${String(Math.min(day + 1, 30)).padStart(2, '0')}T${String(hour + 1).padStart(2, '0')}:${String(minute).padStart(2, '0')}:00Z`
    : null;
  const nextProcessByStatus: Record<PlateStatus, string> = {
    PendingInspect: '质检放行',
    InStock: '抛丸预处理排程',
    Pretreated: '1#数控等离子切割线',
    ReservedWO: '1#数控等离子切割线',
    Remnant: '余料回库登记',
  };
  const workOrderNo = plate.status === 'ReservedWO'
    ? `WO-202606-${String(1_000 + Math.floor(random() * 9_000))}`
    : null;

  return {
    ...plate,
    heatNo: `HT-${String(100_000 + Math.floor(random() * 900_000))}`,
    millName: pick(['演示钢厂甲厂', '演示钢厂乙厂'], random),
    stockInTime,
    pretreatTime,
    workOrderNo,
    nestId: `NEST-${plate.shipNo}-${String(100 + Math.floor(random() * 900))}`,
    cuttingType: pick(['等离子切割', '火焰切割', '激光切割'], random),
    cuttingStation: pick(['1#切割工位', '2#切割工位', '3#切割工位'], random),
    flow: nextProcessByStatus[plate.status],
    nextProcess: nextProcessByStatus[plate.status],
    inspectionCertNo: `MTC-${plate.shipNo}-${String(10_000 + Math.floor(random() * 90_000))}`,
    surfaceGrade: plate.status === 'PendingInspect' ? '未质检' : '合格',
    carNo: `CAR-${String(100 + Math.floor(random() * 900))}`,
    projectNo: `PRJ-${plate.shipNo}`,
    sourceShip: plate.shipNo,
    assDsc: `${plate.blockNo} 演示分段`,
    yardName: '演示钢材堆场',
    layoutType: '库存区',
    isStp: plate.plateType === '余料' ? '余料资材' : '整板资材',
    moveDate: stockInTime,
    moveDatePlanTime: null,
    moveDatePlanner: null,
    invRemark: '离线演示库存记录',
    bomRemark: workOrderNo ? '已关联加工工单' : '待排程',
    isAbnormal: false,
    moveHistory: [...(offlineMoveHistory.get(plate.plateId) ?? [])],
  };
}

function createFallbackPlate(plateId: string): PlateRenderItemDto {
  return {
    plateId,
    plateNo: plateId,
    uniqNo: plateId,
    patNo: `MAT-${plateId}`,
    batchNo: `ST-${plateId.slice(-4)}`,
    shipNo: 'H8001',
    blockNo: 'B100',
    grade: 'CCS-AH36',
    clscd: 'CCS',
    itqlt: 'AH36',
    status: 'InStock',
    rawStatus: '在库',
    plateType: '整板',
    isUrgent: false,
    pileId: 'A-01-01',
    bay: 'A',
    area: '01',
    location: '01',
    layerIndex: 1,
    lengthMm: 12_000,
    widthMm: 2_800,
    thicknessMm: 20,
    weightKg: 5_275,
    weightTons: 5.275,
    posX: 17,
    posY: 0.01,
    posZ: 12.5,
  };
}

function getOfflinePlateDetail(plateId: string, fallbackPlate?: PlateRenderItemDto): PlateDetailDto {
  if (fallbackPlate) return createOfflinePlateDetail(fallbackPlate);

  for (const datasetSize of [2000, 10000] as const) {
    const plate = getOfflineYardDataset(datasetSize).plates.find((item) => item.plateId === plateId);
    if (plate) return createOfflinePlateDetail(plate);
  }

  return createOfflinePlateDetail(createFallbackPlate(plateId));
}

export function fetchGisZones(): Promise<YardApiResponse<GisFeatureCollection>> {
  return requestWithFallback('/yard/gis-zones', parseGisFeatureCollection, () => getOfflineYardDataset(2000).gisZones);
}

export function fetchBays(datasetSize: DatasetSize): Promise<YardApiResponse<BayDto[]>> {
  const params = new URLSearchParams({ datasetSize: String(datasetSize) });
  return requestWithFallback(
    '/yard/bays',
    (payload) => parseApiResult<BayDto[]>(payload, '堆场跨间接口'),
    () => getOfflineYardDataset(datasetSize).bays,
    params,
  );
}

export function fetchPlates(
  datasetSize: DatasetSize,
  filter: PlateFilterCriteria = {},
): Promise<YardApiResponse<PlateRenderItemDto[]>> {
  const params = new URLSearchParams({ datasetSize: String(datasetSize) });
  if (filter.shipNo) params.set('shipNo', filter.shipNo);
  if (filter.grade) params.set('grade', filter.grade);
  if (filter.status) params.set('status', filter.status);
  if (filter.keyword?.trim()) params.set('keyword', filter.keyword.trim());

  return requestWithFallback(
    '/plates',
    (payload) => parseApiResult<PlateRenderItemDto[]>(payload, '钢板列表接口'),
    () => filterOfflinePlates(getOfflineYardDataset(datasetSize).plates, filter),
    params,
  );
}

export function fetchPlateDetail(
  plateId: string,
  fallbackPlate?: PlateRenderItemDto,
): Promise<YardApiResponse<PlateDetailDto>> {
  return requestWithFallback(
    `/plates/${encodeURIComponent(plateId)}`,
    (payload) => parseApiResult<PlateDetailDto>(payload, '钢板详情接口'),
    () => getOfflinePlateDetail(plateId, fallbackPlate),
  );
}

export function fetchYardKpi(datasetSize: DatasetSize): Promise<YardApiResponse<YardKpiDto>> {
  const params = new URLSearchParams({ datasetSize: String(datasetSize) });
  return requestWithFallback(
    '/yard/kpi',
    (payload) => parseApiResult<YardKpiDto>(payload, '堆场 KPI 接口'),
    () => getOfflineYardDataset(datasetSize).kpi,
    params,
  );
}

/** GET /api/yard/sync-version：轻量轮询数据库版本令牌与数据源能力 */
export function fetchSyncVersion(): Promise<YardApiResponse<SyncVersionDto>> {
  return requestWithFallback(
    '/yard/sync-version',
    (payload) => parseApiResult<SyncVersionDto>(payload, '数据库同步版本接口'),
    createOfflineSyncVersion,
  );
}

/**
 * POST /api/plates/{plateId}/move：写回数据库。
 * 4xx 与业务错误原样抛出；仅服务不可达/5xx 时回退到浏览器本地模拟，保证离线演示可操作。
 */
export async function movePlate(
  plateId: string,
  payload: MovePlateRequestDto,
): Promise<YardApiResponse<MovePlateResultDto>> {
  try {
    const response = await requestJson(
      `/plates/${encodeURIComponent(plateId)}/move`,
      undefined,
      { method: 'POST', body: payload },
    );
    const data = parseApiResult<MovePlateResultDto>(response, '钢板移垛接口');
    if (!data.success) throw new ApiBusinessError(data.message || '钢板移垛失败');
    return { data, source: 'online' };
  } catch (error) {
    if (error instanceof ApiBusinessError) throw error;
    if (error instanceof HttpResponseError && error.status < 500) throw error;
    return {
      data: moveOfflinePlate(plateId, payload),
      source: 'offline',
      error: toErrorMessage(error),
    };
  }
}
