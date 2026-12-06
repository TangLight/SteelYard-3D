<script setup lang='ts'>
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue';
import {
  fetchBays,
  fetchGisZones,
  fetchPlateDetail,
  fetchPlates,
  fetchSyncVersion,
  fetchYardKpi,
  getOfflineYardDataset,
  movePlate,
  type DatasetSize,
  type OfflineYardDataset,
} from './api/yardApi';
import { HostBridge } from './bridge/HostBridge';
import { matchesPlateFilter } from './core3d/PlateInstancedLayer';
import { YardSceneManager } from './core3d/YardSceneManager';
import type {
  BayDto,
  EnginePerfStats,
  GisFeatureCollection,
  IYardSceneController,
  MeasureResult,
  MovePlateRequestDto,
  NavigationMode,
  PileDto,
  PlateDetailDto,
  PlateFilterCriteria,
  PlateRenderItemDto,
  PlateStatus,
  ShipSummaryDto,
  SyncVersionDto,
  ViewPreset,
  YardKpiDto,
  YardSceneCallbacks,
} from './types/yard';
import LeftControlPanel from './ui/LeftControlPanel.vue';
import PlateTooltip from './ui/PlateTooltip.vue';
import RightPlateDrawer from './ui/RightPlateDrawer.vue';
import TopKpiHeader from './ui/TopKpiHeader.vue';
import { GRADE_OPTIONS, SHIP_OPTIONS, type ConnectionMode } from './ui/hudConfig';

interface DatasetLoadOptions {
  includeGis?: boolean;
  includeSyncVersion?: boolean;
  providedSyncVersion?: SyncVersionDto | null;
  preserveSelection?: boolean;
  showLoading?: boolean;
  allowOfflineFallback?: boolean;
  focusPlateId?: string;
}

interface DatasetRequestResult {
  dataset: OfflineYardDataset;
  syncVersion: SyncVersionDto | null;
  offline: boolean;
  error: string;
}

const EMPTY_STATUS_COUNTS: Record<PlateStatus, number> = {
  PendingInspect: 0,
  InStock: 0,
  Pretreated: 0,
  ReservedWO: 0,
  Remnant: 0,
};

const sceneContainer = ref<HTMLElement | null>(null);
const datasetSize = ref<DatasetSize>(2000);
const kpi = ref<YardKpiDto | null>(null);
const bays = ref<BayDto[]>([]);
const gisZones = ref<GisFeatureCollection | null>(null);
const plates = ref<PlateRenderItemDto[]>([]);
const filters = reactive<PlateFilterCriteria>({ shipNo: '', grade: '', status: '', keyword: '' });
const highlightCount = ref(0);
const activePreset = ref<ViewPreset>('overview');
const activeBayId = ref<string | null>(null);
const navigationMode = ref<NavigationMode>('orbit');
const thicknessScale = ref<1 | 3>(1);
const measureEnabled = ref(false);
const measureResult = ref<MeasureResult | null>(null);
const selectedPlate = ref<PlateRenderItemDto | null>(null);
const plateDetail = ref<PlateDetailDto | null>(null);
const detailLoading = ref(false);
const detailError = ref('');
const drawerOpen = ref(false);
const loadingDataset = ref(false);
const connectionMode = ref<ConnectionMode>('connecting');
const connectionError = ref('');
const sceneError = ref('');
const syncVersion = ref<SyncVersionDto | null>(null);
const autoSyncEnabled = ref(true);
const syncInFlight = ref(false);
const pilePickMode = ref(false);
const moveLoading = ref(false);
const moveError = ref('');
const moveTarget = reactive({ pileId: '', bay: '', area: '', location: '' });
const tooltipPlate = ref<PlateRenderItemDto | null>(null);
const tooltipPosition = reactive({ x: 0, y: 0, visible: false });
const toast = reactive<{ visible: boolean; message: string; kind: 'info' | 'success' | 'error' }>({
  visible: false,
  message: '',
  kind: 'info',
});
const perf = reactive<EnginePerfStats>({
  fps: 0,
  drawCalls: 0,
  triangles: 0,
  visiblePlates: 0,
  totalPlates: 0,
});

let scene: IYardSceneController | null = null;
let hostBridge: HostBridge | null = null;
let datasetRequestId = 0;
let detailRequestId = 0;
let autoSyncTimer: number | null = null;
let toastTimer: number | null = null;
let lastVersionToken: string | null = null;

const matchedPlates = computed(() => plates.value.filter((plate) => matchesPlateFilter(plate, filters)));
const highlightedPlates = computed(() => matchedPlates.value.slice(0, 20));
const statusCounts = computed<Record<PlateStatus, number>>(() => kpi.value?.byStatus ?? EMPTY_STATUS_COUNTS);
const autoSyncSeconds = computed(() => Math.max(1, syncVersion.value?.autoSyncIntervalSeconds ?? 3));
const canWriteBack = computed(() => (
  connectionMode.value === 'offline' ? true : syncVersion.value?.allowWriteBack ?? false
));

/** 船号汇总完全来自当前库存钢板；只有离线且尚无数据时才回退演示选项 */
const shipSummaries = computed<ShipSummaryDto[]>(() => {
  const summaries = new Map<string, ShipSummaryDto>();
  for (const plate of plates.value) {
    const current = summaries.get(plate.shipNo);
    if (current) {
      current.count += 1;
      current.weightTons += plate.weightTons;
    } else {
      summaries.set(plate.shipNo, {
        shipNo: plate.shipNo,
        shipName: plate.shipNo,
        count: 1,
        weightTons: plate.weightTons,
      });
    }
  }
  const rows = [...summaries.values()]
    .map((summary) => ({ ...summary, weightTons: Math.round(summary.weightTons * 1000) / 1000 }))
    .sort((left, right) => left.shipNo.localeCompare(right.shipNo));
  if (rows.length > 0 || connectionMode.value !== 'offline') return rows;
  return SHIP_OPTIONS.map((shipNo) => ({
    shipNo,
    shipName: `${shipNo} 演示船`,
    count: 0,
    weightTons: 0,
  }));
});

/** 钢级列表完全来自当前库存钢板；只有离线且尚无数据时才回退演示选项 */
const gradeOptions = computed<string[]>(() => {
  const grades = [...new Set(plates.value.map((plate) => plate.grade))].sort();
  if (grades.length > 0 || connectionMode.value !== 'offline') return grades;
  return [...GRADE_OPTIONS];
});

function toErrorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

function toFilterCriteria(): PlateFilterCriteria {
  const criteria: PlateFilterCriteria = {};
  if (filters.shipNo) criteria.shipNo = filters.shipNo;
  if (filters.grade) criteria.grade = filters.grade;
  if (filters.status) criteria.status = filters.status;
  if (filters.keyword?.trim()) criteria.keyword = filters.keyword.trim();
  return criteria;
}

function applyHighlightFilter(): void {
  const localCount = matchedPlates.value.length;
  let engineCount = 0;

  try {
    engineCount = scene?.applyHighlightFilter(toFilterCriteria()) ?? 0;
  } catch (error) {
    sceneError.value = `三维高亮筛选失败：${toErrorMessage(error)}`;
  }

  highlightCount.value = engineCount > 0 || localCount === 0 ? engineCount : localCount;
}

function setFilter(nextFilter: PlateFilterCriteria): void {
  filters.shipNo = nextFilter.shipNo ?? '';
  filters.grade = nextFilter.grade ?? '';
  filters.status = nextFilter.status ?? '';
  filters.keyword = nextFilter.keyword ?? '';
}

function normalizeFilters(): void {
  const shipNumbers = new Set(plates.value.map((plate) => plate.shipNo));
  const grades = new Set(plates.value.map((plate) => plate.grade));
  if (filters.shipNo && !shipNumbers.has(filters.shipNo)) filters.shipNo = '';
  if (filters.grade && !grades.has(filters.grade)) filters.grade = '';
}

function showToast(message: string, kind: 'info' | 'success' | 'error' = 'info'): void {
  if (toastTimer !== null) window.clearTimeout(toastTimer);
  toast.message = message;
  toast.kind = kind;
  toast.visible = true;
  toastTimer = window.setTimeout(() => {
    toast.visible = false;
    toastTimer = null;
  }, 3600);
}

function resetMoveTarget(): void {
  moveTarget.pileId = '';
  moveTarget.bay = '';
  moveTarget.area = '';
  moveTarget.location = '';
  moveError.value = '';
}

function setPilePickMode(enabled: boolean): void {
  pilePickMode.value = enabled;
  if (enabled && measureEnabled.value) {
    measureEnabled.value = false;
    scene?.setMeasureMode(false);
  }
  try {
    scene?.setPilePickMode?.(enabled);
  } catch (error) {
    pilePickMode.value = false;
    sceneError.value = `堆位点选模式切换失败：${toErrorMessage(error)}`;
  }
}

function closeDrawer(): void {
  detailRequestId += 1;
  drawerOpen.value = false;
  selectedPlate.value = null;
  plateDetail.value = null;
  detailLoading.value = false;
  detailError.value = '';
  resetMoveTarget();
  setPilePickMode(false);
  hostBridge?.sendPlateSelected(null);
}

function applySceneData(dataset: OfflineYardDataset, includeGis: boolean): void {
  if (!scene) return;

  try {
    if (includeGis) scene.loadGisZones(dataset.gisZones);
    scene.loadBays(dataset.bays);
    scene.setPlates(dataset.plates);
    applyHighlightFilter();
  } catch (error) {
    sceneError.value = `三维场景刷新失败：${toErrorMessage(error)}`;
  }
}

function useDataset(dataset: OfflineYardDataset, options: DatasetLoadOptions): void {
  const selectedPlateId = selectedPlate.value?.plateId ?? null;
  const updatedSelectedPlate = selectedPlateId
    ? dataset.plates.find((plate) => plate.plateId === selectedPlateId) ?? null
    : null;

  kpi.value = dataset.kpi;
  bays.value = dataset.bays;
  gisZones.value = dataset.gisZones;
  plates.value = dataset.plates;
  perf.totalPlates = dataset.plates.length;
  tooltipPosition.visible = false;
  tooltipPlate.value = null;
  normalizeFilters();

  if (options.preserveSelection && updatedSelectedPlate) {
    selectedPlate.value = updatedSelectedPlate;
    plateDetail.value = null;
    detailError.value = '';
    hostBridge?.sendPlateSelected(updatedSelectedPlate);
  } else if (!options.preserveSelection) {
    closeDrawer();
  }

  applySceneData(dataset, options.includeGis ?? true);

  if (options.preserveSelection && updatedSelectedPlate) {
    if (options.focusPlateId) {
      try {
        scene?.focusPlateById(options.focusPlateId);
      } catch (error) {
        sceneError.value = `钢板定位失败：${toErrorMessage(error)}`;
      }
    }
    void loadPlateDetail(updatedSelectedPlate);
  } else if (options.preserveSelection && selectedPlateId && !scene) {
    closeDrawer();
  }

  if (options.focusPlateId && !options.preserveSelection) {
    try {
      scene?.focusPlateById(options.focusPlateId);
    } catch (error) {
      sceneError.value = `钢板定位失败：${toErrorMessage(error)}`;
    }
  }
}

async function requestDataset(
  size: DatasetSize,
  options: DatasetLoadOptions,
): Promise<DatasetRequestResult> {
  const [gisResponse, baysResponse, platesResponse, kpiResponse, syncResponse] = await Promise.all([
    options.includeGis ? fetchGisZones() : Promise.resolve(null),
    fetchBays(size),
    fetchPlates(size),
    fetchYardKpi(size),
    options.includeSyncVersion ? fetchSyncVersion() : Promise.resolve(null),
  ]);
  const responses = [gisResponse, baysResponse, platesResponse, kpiResponse, syncResponse]
    .filter((response) => response !== null);
  const failedResponse = responses.find((response) => response.source === 'offline');

  if (failedResponse) {
    if (options.allowOfflineFallback === false) {
      throw new Error(failedResponse.error ?? '堆场数据接口不可用');
    }
    return {
      dataset: getOfflineYardDataset(size),
      syncVersion: syncResponse?.data ?? options.providedSyncVersion ?? syncVersion.value,
      offline: true,
      error: failedResponse.error ?? '',
    };
  }

  return {
    dataset: {
      gisZones: gisResponse?.data ?? gisZones.value ?? getOfflineYardDataset(size).gisZones,
      bays: baysResponse.data,
      plates: platesResponse.data,
      kpi: kpiResponse.data,
    },
    syncVersion: syncResponse?.data ?? options.providedSyncVersion ?? syncVersion.value,
    offline: false,
    error: '',
  };
}

async function loadDataset(size: DatasetSize, options: DatasetLoadOptions = {}): Promise<void> {
  const requestId = ++datasetRequestId;
  const showLoading = options.showLoading ?? true;
  if (showLoading) {
    loadingDataset.value = true;
    connectionMode.value = 'connecting';
    connectionError.value = '';
  }

  try {
    const result = await requestDataset(size, options);
    if (requestId !== datasetRequestId) return;

    connectionMode.value = result.offline ? 'offline' : 'online';
    connectionError.value = result.error;
    syncVersion.value = result.syncVersion;
    useDataset(result.dataset, options);
    if (result.syncVersion) lastVersionToken = result.syncVersion.versionToken;
  } catch (error) {
    if (requestId !== datasetRequestId) return;
    if (options.allowOfflineFallback === false) throw error;

    connectionMode.value = 'offline';
    connectionError.value = toErrorMessage(error);
    useDataset(getOfflineYardDataset(size), options);
  } finally {
    if (requestId === datasetRequestId) loadingDataset.value = false;
  }
}

async function loadPlateDetail(plate: PlateRenderItemDto): Promise<void> {
  const requestId = ++detailRequestId;
  detailLoading.value = true;
  detailError.value = '';

  try {
    const response = await fetchPlateDetail(plate.plateId, plate);
    if (requestId !== detailRequestId) return;

    plateDetail.value = response.data;
  } catch (error) {
    if (requestId !== detailRequestId) return;
    plateDetail.value = null;
    detailError.value = `履历加载失败：${toErrorMessage(error)}`;
  } finally {
    if (requestId === detailRequestId) detailLoading.value = false;
  }
}

function selectPlate(plate: PlateRenderItemDto, focus: boolean): void {
  const changed = selectedPlate.value?.plateId !== plate.plateId;
  selectedPlate.value = plate;
  drawerOpen.value = true;

  if (changed) resetMoveTarget();

  if (focus) {
    try {
      scene?.focusPlateById(plate.plateId);
    } catch (error) {
      sceneError.value = `钢板定位失败：${toErrorMessage(error)}`;
    }
  }

  if (changed || !plateDetail.value) void loadPlateDetail(plate);
  hostBridge?.sendPlateSelected(plate);
}

function setPreset(preset: ViewPreset): void {
  activePreset.value = preset;
  try {
    scene?.flyToPreset(preset);
  } catch (error) {
    sceneError.value = `视角切换失败：${toErrorMessage(error)}`;
  }
}

/** 切换镜头交互模式：旋转（左键旋转）/ 平移（左键直接拖着堆场走） */
function setNavigationMode(mode: NavigationMode): void {
  navigationMode.value = mode;
  try {
    scene?.setNavigationMode?.(mode);
  } catch (error) {
    sceneError.value = `镜头模式切换失败：${toErrorMessage(error)}`;
  }
}

const orbitModeClass = computed(() => (
  navigationMode.value === 'orbit' ? 'nav-mode-button is-active' : 'nav-mode-button'
));
const panModeClass = computed(() => (
  navigationMode.value === 'pan' ? 'nav-mode-button is-active' : 'nav-mode-button'
));

function selectOrbitMode(): void {
  setNavigationMode('orbit');
}

function selectPanMode(): void {
  setNavigationMode('pan');
}

/** 一键适配全景：飞向完整框住当前真实堆场的最佳视角 */
function fitAllView(): void {
  activePreset.value = 'overview';
  try {
    scene?.fitAll?.();
  } catch (error) {
    sceneError.value = `全景适配失败：${toErrorMessage(error)}`;
  }
}

/** 点击 BAY 芯片：高亮该项并平滑飞向对应跨区 */
function focusBay(bayId: string): void {
  activeBayId.value = bayId;
  try {
    scene?.focusBayById?.(bayId);
  } catch (error) {
    sceneError.value = `跨区定位失败：${toErrorMessage(error)}`;
  }
}

function setDatasetSize(size: DatasetSize): void {
  if (size === datasetSize.value) return;
  datasetSize.value = size;
  void loadDataset(size);
}

function setThicknessScale(scale: 1 | 3): void {
  thicknessScale.value = scale;
  try {
    scene?.setThicknessScale(scale);
  } catch (error) {
    sceneError.value = `厚度比例切换失败：${toErrorMessage(error)}`;
  }
}

function toggleMeasure(): void {
  const nextEnabled = !measureEnabled.value;
  if (nextEnabled) setPilePickMode(false);
  measureEnabled.value = nextEnabled;
  try {
    scene?.setMeasureMode(nextEnabled);
  } catch (error) {
    measureEnabled.value = !nextEnabled;
    sceneError.value = `测距模式切换失败：${toErrorMessage(error)}`;
  }
}

function clearMeasure(): void {
  try {
    scene?.clearMeasurements();
    measureResult.value = null;
  } catch (error) {
    sceneError.value = `标尺清除失败：${toErrorMessage(error)}`;
  }
}

function handlePlateSelected(plate: PlateRenderItemDto | null): void {
  if (plate) selectPlate(plate, false);
  else closeDrawer();
}

function handlePlateHovered(
  plate: PlateRenderItemDto | null,
  screenPos?: { x: number; y: number },
): void {
  if (!plate || !screenPos) {
    tooltipPosition.visible = false;
    tooltipPlate.value = null;
    return;
  }

  tooltipPlate.value = plate;
  tooltipPosition.x = Math.max(12, Math.min(screenPos.x + 18, window.innerWidth - 290));
  tooltipPosition.y = Math.max(12, Math.min(screenPos.y + 18, window.innerHeight - 150));
  tooltipPosition.visible = true;
}

function handleZoneClicked(_zoneId: string, category: string): void {
  if (category === 'steel_yard') setPreset('yard_interior');
}

function handlePilePicked(pile: PileDto): void {
  moveTarget.pileId = pile.pileId;
  moveTarget.bay = pile.bay;
  moveTarget.area = pile.area;
  moveTarget.location = pile.location;
  moveError.value = '';
  setPilePickMode(false);
}

function handlePerfUpdate(stats: EnginePerfStats): void {
  Object.assign(perf, stats);
}

function handleMeasureUpdate(result: MeasureResult | null): void {
  measureResult.value = result;
}

function updateMoveTarget(patch: Partial<typeof moveTarget>): void {
  Object.assign(moveTarget, patch);
  moveError.value = '';
}

async function handleMovePlate(payload: MovePlateRequestDto): Promise<void> {
  const plate = selectedPlate.value;
  if (!plate || moveLoading.value) return;

  moveLoading.value = true;
  moveError.value = '';
  try {
    const response = await movePlate(plate.uniqNo, payload);
    setPilePickMode(false);
    try {
      await loadDataset(datasetSize.value, {
        includeGis: false,
        includeSyncVersion: true,
        preserveSelection: true,
        showLoading: false,
        allowOfflineFallback: response.source === 'offline',
        focusPlateId: plate.uniqNo,
      });
    } catch (refreshError) {
      throw new Error(`移垛已成功，但场景刷新失败：${toErrorMessage(refreshError)}`);
    }
    showToast(response.data.message || '移垛成功，已写回数据库', 'success');
  } catch (error) {
    moveError.value = toErrorMessage(error);
    showToast(moveError.value, 'error');
  } finally {
    moveLoading.value = false;
  }
}

function stopAutoSync(): void {
  if (autoSyncTimer === null) return;
  window.clearInterval(autoSyncTimer);
  autoSyncTimer = null;
}

function restartAutoSync(): void {
  stopAutoSync();
  if (!autoSyncEnabled.value) return;
  autoSyncTimer = window.setInterval(() => {
    void pollSyncVersion();
  }, autoSyncSeconds.value * 1000);
}

/** 自动轮询只请求轻量版本接口；令牌变化才静默刷新 Bays + Plates + KPI */
async function pollSyncVersion(): Promise<void> {
  if (syncInFlight.value || loadingDataset.value || moveLoading.value) return;
  syncInFlight.value = true;

  try {
    const response = await fetchSyncVersion();
    if (response.source === 'offline') {
      connectionMode.value = 'offline';
      connectionError.value = response.error ?? '';
      syncVersion.value = response.data;
      lastVersionToken = response.data.versionToken;
      return;
    }

    const previousToken = lastVersionToken;
    const wasOffline = connectionMode.value === 'offline';
    syncVersion.value = response.data;
    connectionMode.value = 'online';
    connectionError.value = '';
    const versionChanged = previousToken !== null && previousToken !== response.data.versionToken;
    if (versionChanged || wasOffline) {
      await loadDataset(datasetSize.value, {
        includeGis: false,
        includeSyncVersion: false,
        providedSyncVersion: response.data,
        preserveSelection: true,
        showLoading: false,
      });
    }
    if (versionChanged) {
      showToast('检测到数据库变更，已自动同步最新库位', 'success');
    }
    lastVersionToken = response.data.versionToken;
  } catch (error) {
    connectionError.value = toErrorMessage(error);
  } finally {
    syncInFlight.value = false;
  }
}

/** 立即同步：先取版本令牌，再刷新 Bays + Plates + KPI（不重置相机与当前选中） */
async function syncNow(): Promise<void> {
  if (syncInFlight.value || loadingDataset.value || moveLoading.value) return;
  syncInFlight.value = true;

  try {
    const response = await fetchSyncVersion();
    syncVersion.value = response.data;
    await loadDataset(datasetSize.value, {
      includeGis: false,
      includeSyncVersion: false,
      providedSyncVersion: response.data,
      preserveSelection: true,
      showLoading: false,
    });
    lastVersionToken = response.data.versionToken;
  } catch (error) {
    sceneError.value = `立即同步失败：${toErrorMessage(error)}`;
  } finally {
    syncInFlight.value = false;
  }
}

const sceneCallbacks: YardSceneCallbacks = {
  onPlateSelected: handlePlateSelected,
  onPlateHovered: handlePlateHovered,
  onZoneClicked: handleZoneClicked,
  onPilePicked: handlePilePicked,
  onPerfUpdate: handlePerfUpdate,
  onMeasureUpdate: handleMeasureUpdate,
};

watch(filters, applyHighlightFilter, { deep: true });
watch([autoSyncEnabled, autoSyncSeconds], restartAutoSync);

onMounted(() => {
  hostBridge = new HostBridge({
    onLocatePlate: (plateId) => {
      const found = plates.value.find((item) => item.plateId === plateId);
      if (found) selectPlate(found, true);
      else scene?.focusPlateById(plateId);
    },
    onApplyFilter: (incomingFilter) => {
      setFilter(incomingFilter);
    },
  });
  if (sceneContainer.value) {
    try {
      scene = new YardSceneManager(sceneContainer.value, sceneCallbacks);
      scene.setThicknessScale(thicknessScale.value);
    } catch (error) {
      scene = null;
      sceneError.value = `三维引擎初始化失败：${toErrorMessage(error)}`;
    }
  }
  void loadDataset(datasetSize.value).finally(restartAutoSync);
});

onBeforeUnmount(() => {
  datasetRequestId += 1;
  detailRequestId += 1;
  stopAutoSync();
  if (toastTimer !== null) window.clearTimeout(toastTimer);
  hostBridge?.dispose();
  hostBridge = null;
  scene?.dispose();
  scene = null;
});
</script>

<template>
  <div class='yard-app'>
    <div ref='sceneContainer' class='scene-canvas' aria-label='钢材堆场三维场景'></div>

    <div class='hud-shell'>
      <TopKpiHeader
        :kpi='kpi'
        :perf='perf'
        :connection-mode='connectionMode'
        :connection-error='connectionError'
        :dataset-size='datasetSize'
        :sync-version='syncVersion'
        :auto-sync-enabled='autoSyncEnabled'
        :sync-in-flight='syncInFlight'
        @toggle-auto-sync='autoSyncEnabled = !autoSyncEnabled'
        @sync-now='syncNow'
      />

      <LeftControlPanel
        :active-preset='activePreset'
        :dataset-size='datasetSize'
        :provider='syncVersion?.provider ?? null'
        :bays='bays'
        :thickness-scale='thicknessScale'
        :measure-enabled='measureEnabled'
        :measure-result='measureResult'
        :filters='filters'
        :ship-summaries='shipSummaries'
        :grade-options='gradeOptions'
        :total-weight-tons='kpi?.totalWeightTons ?? 0'
        :status-counts='statusCounts'
        :highlight-count='highlightCount'
        :highlighted-plates='highlightedPlates'
        :selected-plate-id='selectedPlate?.plateId ?? null'
        :active-bay-id='activeBayId'
        :loading='loadingDataset'
        @preset='setPreset'
        @bay-focus='focusBay'
        @dataset-size='setDatasetSize'
        @thickness-scale='setThicknessScale'
        @measure-toggle='toggleMeasure'
        @measure-clear='clearMeasure'
        @filter-change='setFilter'
        @plate-focus='(plate) => selectPlate(plate, true)'
      />

      <RightPlateDrawer
        :open='drawerOpen'
        :plate='selectedPlate'
        :detail='plateDetail'
        :loading='detailLoading'
        :error='detailError'
        :bays='bays'
        :target='moveTarget'
        :pile-pick-mode='pilePickMode'
        :move-loading='moveLoading'
        :move-error='moveError'
        :can-write-back='canWriteBack'
        @close='closeDrawer'
        @target-change='updateMoveTarget'
        @pile-pick-toggle='setPilePickMode(!pilePickMode)'
        @move-plate='handleMovePlate'
      />

      <PlateTooltip
        :plate='tooltipPlate'
        :x='tooltipPosition.x'
        :y='tooltipPosition.y'
        :visible='tooltipPosition.visible'
      />

      <div class='nav-toolbar' role='toolbar' aria-label='三维视口导航'>
        <div class='nav-mode-switch'>
          <button type='button' :class='orbitModeClass' @click='selectOrbitMode'>
            旋转
          </button>
          <button type='button' :class='panModeClass' @click='selectPanMode'>
            平移
          </button>
        </div>
        <button type='button' class='nav-fit-button' @click='fitAllView'>全景适配</button>
        <span class='nav-hint'>左键旋转/平移 · 右键平移 · 滚轮缩放 · WASD 漫游</span>
      </div>
    </div>

    <div v-if='toast.visible' :class='`hud-toast is-${toast.kind}`' role='status'>
      <i></i>
      {{ toast.message }}
    </div>
    <div v-if='loadingDataset' class='hud-status-pill'>
      <i></i>
      正在同步钢材堆场场景数据...
    </div>
    <div v-if='sceneError' class='hud-scene-error'>{{ sceneError }}</div>
  </div>
</template>

<style scoped>
.nav-toolbar {
  position: absolute;
  bottom: 16px;
  left: 50%;
  z-index: 15;
  display: flex;
  max-width: calc(100vw - 780px);
  align-items: center;
  gap: 10px;
  padding: 6px 12px;
  transform: translateX(-50%);
  border: 1px solid var(--yard-line);
  border-radius: 4px;
  background: rgba(7, 17, 32, 0.72);
  box-shadow: 0 0 18px rgba(14, 165, 233, 0.16);
  backdrop-filter: blur(12px) saturate(140%);
  -webkit-backdrop-filter: blur(12px) saturate(140%);
  color: var(--yard-muted);
  font-size: 11px;
  pointer-events: auto;
  white-space: nowrap;
}

.nav-mode-switch {
  display: flex;
  gap: 4px;
}

.nav-mode-button,
.nav-fit-button {
  padding: 4px 10px;
  border: 1px solid rgba(14, 165, 233, 0.35);
  border-radius: 3px;
  background: rgba(6, 13, 26, 0.6);
  color: var(--yard-text);
  cursor: pointer;
  font-size: 11px;
  transition:
    border-color 160ms ease,
    background-color 160ms ease,
    color 160ms ease;
}

.nav-mode-button:hover,
.nav-fit-button:hover {
  border-color: var(--yard-cyan-bright);
  color: #e0f2fe;
}

.nav-mode-button.is-active {
  border-color: var(--yard-cyan-bright);
  background: var(--yard-cyan-soft);
  color: #e0f2fe;
}

.nav-fit-button {
  border-color: rgba(56, 189, 248, 0.55);
  color: var(--yard-cyan-bright);
}

.nav-hint {
  overflow: hidden;
  color: var(--yard-muted);
  letter-spacing: 0.04em;
  text-overflow: ellipsis;
}

@media (max-width: 1180px) {
  .nav-toolbar {
    max-width: calc(100vw - 720px);
  }

  .nav-hint {
    display: none;
  }
}
</style>
