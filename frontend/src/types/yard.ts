/**
 * 全局前后端接口数据契约与三维引擎控制接口（冻结契约，严禁私自修改字段名或方法签名）
 */

export type PlateStatus =
  | 'PendingInspect' // 待检（琥珀色）
  | 'InStock'        // 在库合格（海蓝色）
  | 'Pretreated'     // 已抛丸预处理（青绿色）
  | 'ReservedWO'     // 工单锁定待出库（亮橙色）
  | 'Remnant';       // 余料板（紫红色）

export interface ApiResult<T> {
  code: number;
  total?: number;
  message?: string;
  data: T;
}

export type GisZoneCategory =
  | 'quayside'
  | 'steel_yard'
  | 'pretreatment'
  | 'cutting_shop'
  | 'block_shop';

export interface GisZoneProperties {
  zoneId: string;
  name: string;
  category: GisZoneCategory;
  height: number;
  interactive: boolean;
  description?: string;
}

export interface GisZoneFeature {
  type: 'Feature';
  properties: GisZoneProperties;
  geometry: {
    type: 'Polygon';
    coordinates: number[][][]; // [[[x, z], ...]] 平面米制坐标
  };
}

export interface GisFeatureCollection {
  type: 'FeatureCollection';
  features: GisZoneFeature[];
}

export interface PileDto {
  pileId: string;
  bayId: string;
  row: number;
  col: number;
  centerX: number;
  centerZ: number;
  maxLayers: number;
  currentLayers: number;
}

export interface BayDto {
  bayId: string;
  name: string;
  originX: number;
  originZ: number;
  lengthX: number;
  widthZ: number;
  craneSpanZ: number;
  craneRailHeightY: number;
  craneRestX: number;
  piles: PileDto[];
}

export interface PlateRenderItemDto {
  plateId: string;
  plateNo: string;
  shipNo: string;
  blockNo: string;
  grade: string;
  status: PlateStatus;
  pileId: string;
  layerIndex: number; // 从 1 开始，自下而上堆叠层号
  lengthMm: number;
  widthMm: number;
  thicknessMm: number;
  weightTons: number;
  posX: number;       // 垛位中心 X（米）
  posY: number;       // 1x 比例下钢板中心高度 Y（米）
  posZ: number;       // 垛位中心 Z（米）
}

export interface PlateDetailDto extends PlateRenderItemDto {
  heatNo: string;
  millName: string;
  stockInTime: string;
  pretreatTime: string | null;
  workOrderNo: string | null;
  nextProcess: string;
  inspectionCertNo: string;
  surfaceGrade: string;
}

export interface ShipSummaryDto {
  shipNo: string;
  shipName: string;
  count: number;
  weightTons: number;
}

export interface TodayFlowDto {
  preStockIn: number;
  pretreated: number;
  outboundCutting: number;
  remnantReturn: number;
}

export interface YardKpiDto {
  datasetSize: number;
  totalPlates: number;
  totalWeightTons: number;
  totalPiles: number;
  occupiedPiles: number;
  pileOccupancyRate: number;
  byStatus: Record<PlateStatus, number>;
  byShip: ShipSummaryDto[];
  todayFlow: TodayFlowDto;
}

export interface PlateFilterCriteria {
  shipNo?: string;
  grade?: string;
  status?: PlateStatus | '';
}

export interface EnginePerfStats {
  fps: number;
  drawCalls: number;
  triangles: number;
  visiblePlates: number;
  totalPlates: number;
}

export interface MeasureResult {
  distanceMeters: number;
  start: [number, number, number];
  end: [number, number, number];
}

export type ViewPreset = 'overview' | 'yard_interior' | 'bay_01' | 'bay_02' | 'crane_cab';

export interface YardSceneCallbacks {
  onPlateSelected?: (plate: PlateRenderItemDto | null) => void;
  onPlateHovered?: (plate: PlateRenderItemDto | null, screenPos?: { x: number; y: number }) => void;
  onZoneClicked?: (zoneId: string, category: GisZoneCategory) => void;
  onPerfUpdate?: (stats: EnginePerfStats) => void;
  onMeasureUpdate?: (result: MeasureResult | null) => void;
}

export interface IYardSceneController {
  loadGisZones(geojson: GisFeatureCollection): void;
  loadBays(bays: BayDto[]): void;
  setPlates(plates: PlateRenderItemDto[]): void;
  applyHighlightFilter(filter: PlateFilterCriteria): number;
  focusPlateById(plateId: string): void;
  flyToPreset(preset: ViewPreset): void;
  setThicknessScale(scale: 1 | 3): void;
  setMeasureMode(enabled: boolean): void;
  clearMeasurements(): void;
  dispose(): void;
}
