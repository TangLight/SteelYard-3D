/**
 * 全局前后端接口数据契约与三维引擎控制接口（对齐钢材系统 SM 真实字段与多库双向联动契约）
 */

export type PlateStatus =
  | 'PendingInspect' // 待检/未质检（琥珀色）
  | 'InStock'        // 在库合格（海蓝色）
  | 'Pretreated'     // 预处理（青绿色）
  | 'ReservedWO'     // 工单锁定/紧急资材（亮橙色）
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
    coordinates: number[][][];
  };
}

export interface GisFeatureCollection {
  type: 'FeatureCollection';
  features: GisZoneFeature[];
}

export interface PileDto {
  pileId: string;        // 组合唯一键：BAY-AREA-LOCATION
  bayId: string;         // 所属跨间 ID
  bay: string;           // 数据库原字段 Layout.BAY
  area: string;          // 数据库原字段 Layout.Area
  location: string;      // 数据库原字段 Layout.Location
  layoutType?: string;   // 数据库原字段 Layout.Type（库存区/准备区/卸货区）
  yardName?: string;     // 关联 ASS_Basic.dbo.Yard.Name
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
  yardName?: string;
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
  plateId: string;       // 主业务键，对应 SteelINV.UniqNo
  plateNo: string;       // 显示板号（UniqNo）
  uniqNo: string;        // SteelINV.UniqNo（唯一号）
  patNo?: string;        // SteelINV.PatNo（材料编号）
  batchNo?: string;      // SteelINV.BatchNo（钢印号）
  shipNo: string;        // SteelINV.ShipNo（船号）
  blockNo: string;       // SteelINV.BlockNo（分段号）
  grade: string;         // 组合显示：CLSCD-ITQLT（船级+材质）
  clscd?: string;        // SteelINV.CLSCD（船级）
  itqlt?: string;        // SteelINV.ITQLT（材质）
  status: PlateStatus;   // 三维渲染归类状态
  rawStatus: string;     // SteelINV.Status 数据库原始值（如：在库 / 预处理）
  plateType?: string;    // SteelINV.PlateType（整板 / 余料）
  isUrgent?: boolean;    // SteelINV.IsUrgentPlate / RMCHK
  pileId: string;        // BAY-AREA-LOCATION
  bay: string;           // SteelINV.BAY
  area: string;          // SteelINV.AREA
  location: string;      // SteelINV.LOCATION
  layerIndex: number;    // SteelINV.LAYER（层号，从 1 开始）
  lengthMm: number;      // SteelINV.Length
  widthMm: number;       // SteelINV.Width
  thicknessMm: number;   // SteelINV.Thickness
  weightKg: number;      // SteelINV.Weight（原生 kg）
  weightTons: number;    // 折算吨重（Weight / 1000）
  posX: number;          // 垛位中心 X（米）
  posY: number;          // 1x 比例下钢板中心高度 Y（米）
  posZ: number;          // 垛位中心 Z（米）
}

export interface MoveHistoryItemDto {
  id: string;
  uniqNo: string;
  operateTime: string;
  moveUser: string;
  programType: string;
  fromBay: string;
  fromArea: string;
  fromLocation: string;
  fromLayer: number;
  toBay: string;
  toArea: string;
  toLocation: string;
  toLayer: number;
  remark: string;
}

export interface PlateDetailDto extends PlateRenderItemDto {
  heatNo: string;               // SteelINV.HeatNo（炉批号）
  millName: string;             // SteelINV.Supplier（供应商/钢厂）
  stockInTime: string;          // 入库/操作时间 OperateTime
  pretreatTime: string | null;  // 预处理时间 / 计划预处理完成日 PreTreatFinish
  workOrderNo: string | null;   // SteelBOM.SteelMaterials.WONo（加工工单号）
  nestId?: string | null;       // SteelBOM.SteelMaterials.NestID（套料板编号）
  cuttingType?: string | null;  // SteelBOM.SteelMaterials.CuttingType（切割方式）
  cuttingStation?: string | null; // SteelINV.Cutting_Station（切割工位）
  flow?: string | null;         // SteelBOM.SteelMaterials.Flow（流向）
  nextProcess: string;          // 综合下道去向展示
  inspectionCertNo: string;     // SteelINV.CertNo（质量证明书号）
  surfaceGrade: string;         // 质检状态 Information（合格/未质检/不合格）
  carNo?: string | null;        // SteelINV.CarNo（装船/车船号）
  projectNo?: string | null;    // ASS_Basic.ProjectInfo.ProjectNo（工程号）
  sourceShip?: string | null;   // SteelINV.SourceShip（源船号）
  assDsc?: string | null;       // ASS_Basic.AssemblyInfo.AssDSC（分段描述）
  yardName?: string | null;     // ASS_Basic.Yard.Name（厂区名称）
  layoutType?: string | null;   // Layout.Type（堆位类型）
  isStp?: string | null;        // SteelINV.ISSTP（资材区分）
  moveDate?: string | null;     // SteelINV.MoveDate（移动日期）
  moveDatePlanTime?: string | null; // SteelINV.MoveDatePlanTime（计划移动指定时间）
  moveDatePlanner?: string | null;  // SteelINV.MoveDatePlanner（移动指定人）
  invRemark?: string | null;    // SteelINV.INVRMDSC / RMDSC（库存备注）
  bomRemark?: string | null;    // SteelBOM.SteelMaterials.RMDSC（取材备注）
  isAbnormal?: boolean;         // SteelINV.IsAbnormal（异常标记）
  moveHistory?: MoveHistoryItemDto[]; // HistoryMove 移库履历记录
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

export interface SyncVersionDto {
  provider: 'SqlServer' | 'DemoSqlite';
  allowWriteBack: boolean;
  autoSyncIntervalSeconds: number;
  databaseSummary: string;
  versionToken: string;
  plateCount: number;
  serverTime: string;
}

export interface MovePlateRequestDto {
  targetPileId?: string;
  toBay: string;
  toArea: string;
  toLocation: string;
  operatorId?: string;
  operatorName?: string;
  remark?: string;
  isPlanMove?: boolean;
}

export interface MovePlateResultDto {
  success: boolean;
  message: string;
  uniqNo: string;
  fromPosition: string;
  toPosition: string;
  toLayer: number;
}

export interface PlateFilterCriteria {
  shipNo?: string;
  grade?: string;
  status?: PlateStatus | '';
  keyword?: string; // 支持按 UniqNo / 钢印号 BatchNo / 材料编号 PatNo 模糊检索定位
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

/** 镜头交互模式：orbit = 左键旋转/右键平移；pan = 左键平移/右键旋转 */
export type NavigationMode = 'orbit' | 'pan';

export interface YardSceneCallbacks {
  onPlateSelected?: (plate: PlateRenderItemDto | null) => void;
  onPlateHovered?: (plate: PlateRenderItemDto | null, screenPos?: { x: number; y: number }) => void;
  onZoneClicked?: (zoneId: string, category: GisZoneCategory) => void;
  onPilePicked?: (pile: PileDto) => void;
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
  setPilePickMode?(enabled: boolean): void;
  /** 切换镜头交互模式（orbit / pan） */
  setNavigationMode?(mode: NavigationMode): void;
  /** 一键适配全景：飞向完整框住当前真实堆场的最佳视角 */
  fitAll?(): void;
  /** 平滑飞向指定跨区（BAY），按跨间长宽与龙门吊轨高自适应斜视距离 */
  focusBayById?(bayId: string): void;
  clearMeasurements(): void;
  dispose(): void;
}
