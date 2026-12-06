<script setup lang='ts'>
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue';
import {
  fetchBays,
  fetchGisZones,
  fetchPlateDetail,
  fetchPlates,
  fetchYardKpi,
  getOfflineYardDataset,
  type DatasetSize,
  type OfflineYardDataset,
} from './api/yardApi';
import { HostBridge } from './bridge/HostBridge';
import { YardSceneManager } from './core3d/YardSceneManager';
import type {
  EnginePerfStats,
  IYardSceneController,
  MeasureResult,
  PlateDetailDto,
  PlateFilterCriteria,
  PlateRenderItemDto,
  PlateStatus,
  ShipSummaryDto,
  ViewPreset,
  YardKpiDto,
  YardSceneCallbacks,
} from './types/yard';
import LeftControlPanel from './ui/LeftControlPanel.vue';
import PlateTooltip from './ui/PlateTooltip.vue';
import RightPlateDrawer from './ui/RightPlateDrawer.vue';
import TopKpiHeader from './ui/TopKpiHeader.vue';
import { SHIP_OPTIONS, type ConnectionMode } from './ui/hudConfig';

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
const plates = ref<PlateRenderItemDto[]>([]);
const filters = reactive<PlateFilterCriteria>({ shipNo: '', grade: '', status: '' });
const highlightCount = ref(0);
const activePreset = ref<ViewPreset>('overview');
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
const tooltipPlate = ref<PlateRenderItemDto | null>(null);
const tooltipPosition = reactive({ x: 0, y: 0, visible: false });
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

const matchedPlates = computed(() => plates.value.filter((plate) => (
  (!filters.shipNo || plate.shipNo === filters.shipNo)
  && (!filters.grade || plate.grade === filters.grade)
  && (!filters.status || plate.status === filters.status)
)));

const highlightedPlates = computed(() => matchedPlates.value.slice(0, 20));
const statusCounts = computed<Record<PlateStatus, number>>(() => kpi.value?.byStatus ?? EMPTY_STATUS_COUNTS);
const shipSummaries = computed<ShipSummaryDto[]>(() => SHIP_OPTIONS.map((shipNo) => (
  kpi.value?.byShip.find((summary) => summary.shipNo === shipNo) ?? {
    shipNo,
    shipName: `${shipNo} 演示船`,
    count: 0,
    weightTons: 0,
  }
)));

function toErrorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

function toFilterCriteria(): PlateFilterCriteria {
  const criteria: PlateFilterCriteria = {};
  if (filters.shipNo) criteria.shipNo = filters.shipNo;
  if (filters.grade) criteria.grade = filters.grade;
  if (filters.status) criteria.status = filters.status;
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
}

function closeDrawer(): void {
  detailRequestId += 1;
  drawerOpen.value = false;
  selectedPlate.value = null;
  plateDetail.value = null;
  detailLoading.value = false;
  detailError.value = '';
  hostBridge?.sendPlateSelected(null);
}

function applySceneData(dataset: OfflineYardDataset): void {
  if (!scene) return;

  try {
    scene.loadGisZones(dataset.gisZones);
    scene.loadBays(dataset.bays);
    scene.setPlates(dataset.plates);
    applyHighlightFilter();
  } catch (error) {
    sceneError.value = `三维场景刷新失败：${toErrorMessage(error)}`;
  }
}

function useDataset(dataset: OfflineYardDataset): void {
  kpi.value = dataset.kpi;
  plates.value = dataset.plates;
  perf.totalPlates = dataset.plates.length;
  tooltipPosition.visible = false;
  tooltipPlate.value = null;
  closeDrawer();
  applySceneData(dataset);
}

async function loadDataset(size: DatasetSize): Promise<void> {
  const requestId = ++datasetRequestId;
  loadingDataset.value = true;
  connectionMode.value = 'connecting';
  connectionError.value = '';

  try {
    const responses = await Promise.all([
      fetchGisZones(),
      fetchBays(size),
      fetchPlates(size),
      fetchYardKpi(size),
    ]);
    if (requestId !== datasetRequestId) return;

    const failedResponse = responses.find((response) => response.source === 'offline');
    const dataset: OfflineYardDataset = failedResponse
      ? getOfflineYardDataset(size)
      : {
          gisZones: responses[0].data,
          bays: responses[1].data,
          plates: responses[2].data,
          kpi: responses[3].data,
        };

    connectionMode.value = failedResponse ? 'offline' : 'online';
    connectionError.value = failedResponse?.error ?? '';
    useDataset(dataset);
  } catch (error) {
    if (requestId !== datasetRequestId) return;

    connectionMode.value = 'offline';
    connectionError.value = toErrorMessage(error);
    useDataset(getOfflineYardDataset(size));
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
    if (response.source === 'offline') {
      connectionMode.value = 'offline';
      connectionError.value = response.error ?? '钢板详情接口不可用';
    }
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
  measureEnabled.value = !measureEnabled.value;
  try {
    scene?.setMeasureMode(measureEnabled.value);
  } catch (error) {
    measureEnabled.value = !measureEnabled.value;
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

function handlePerfUpdate(stats: EnginePerfStats): void {
  Object.assign(perf, stats);
}

function handleMeasureUpdate(result: MeasureResult | null): void {
  measureResult.value = result;
}

const sceneCallbacks: YardSceneCallbacks = {
  onPlateSelected: handlePlateSelected,
  onPlateHovered: handlePlateHovered,
  onZoneClicked: handleZoneClicked,
  onPerfUpdate: handlePerfUpdate,
  onMeasureUpdate: handleMeasureUpdate,
};

watch(filters, applyHighlightFilter, { deep: true });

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
  void loadDataset(datasetSize.value);
});

onBeforeUnmount(() => {
  datasetRequestId += 1;
  detailRequestId += 1;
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
      />

      <LeftControlPanel
        :active-preset='activePreset'
        :dataset-size='datasetSize'
        :thickness-scale='thicknessScale'
        :measure-enabled='measureEnabled'
        :measure-result='measureResult'
        :filters='filters'
        :ship-summaries='shipSummaries'
        :total-weight-tons='kpi?.totalWeightTons ?? 0'
        :status-counts='statusCounts'
        :highlight-count='highlightCount'
        :highlighted-plates='highlightedPlates'
        :selected-plate-id='selectedPlate?.plateId ?? null'
        :loading='loadingDataset'
        @preset='setPreset'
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
        @close='closeDrawer'
      />

      <PlateTooltip
        :plate='tooltipPlate'
        :x='tooltipPosition.x'
        :y='tooltipPosition.y'
        :visible='tooltipPosition.visible'
      />
    </div>

    <div v-if='loadingDataset' class='hud-status-pill'>
      <i></i>
      正在同步 {{ datasetSize.toLocaleString(`zh-CN`) }} 张钢板场景数据...
    </div>
    <div v-if='sceneError' class='hud-scene-error'>{{ sceneError }}</div>
  </div>
</template>
