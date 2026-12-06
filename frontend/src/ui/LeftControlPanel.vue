<script setup lang='ts'>
import { computed } from 'vue';
import type { DatasetSize } from '../api/yardApi';
import type {
  BayDto,
  MeasureResult,
  PlateFilterCriteria,
  PlateRenderItemDto,
  PlateStatus,
  ShipSummaryDto,
  SyncVersionDto,
  ViewPreset,
} from '../types/yard';
import {
  formatDecimal,
  formatInteger,
  formatPlateSpec,
  STATUS_META,
  STATUS_OPTIONS,
  VIEW_PRESETS,
} from './hudConfig';

const props = defineProps<{
  activePreset: ViewPreset;
  datasetSize: DatasetSize;
  provider: SyncVersionDto['provider'] | null;
  bays: BayDto[];
  thicknessScale: 1 | 3;
  measureEnabled: boolean;
  measureResult: MeasureResult | null;
  filters: PlateFilterCriteria;
  shipSummaries: ShipSummaryDto[];
  gradeOptions: string[];
  totalWeightTons: number;
  statusCounts: Record<PlateStatus, number>;
  highlightCount: number;
  highlightedPlates: PlateRenderItemDto[];
  selectedPlateId: string | null;
  activeBayId: string | null;
  loading: boolean;
}>();

const emit = defineEmits<{
  preset: [preset: ViewPreset];
  'bay-focus': [bayId: string];
  'dataset-size': [size: DatasetSize];
  'thickness-scale': [scale: 1 | 3];
  'measure-toggle': [];
  'measure-clear': [];
  'filter-change': [filter: PlateFilterCriteria];
  'plate-focus': [plate: PlateRenderItemDto];
}>();

const shipRows = computed(() => props.shipSummaries);

function updateFilter(patch: Partial<PlateFilterCriteria>): void {
  emit('filter-change', { ...props.filters, ...patch });
}

function updateKeyword(event: Event): void {
  updateFilter({ keyword: (event.target as HTMLInputElement).value });
}

function presetLabel(preset: ViewPreset): string {
  return VIEW_PRESETS.find((item) => item.value === preset)?.label ?? preset;
}

/** BAY 芯片文字：统一去掉末尾的跨字，取不到名称时回退到跨区编号 */
function bayLabel(bay: BayDto): string {
  const raw = (bay.name || bay.bayId || '').trim();
  const stripped = raw.replace(/跨$/, '').trim();
  return stripped || bay.bayId;
}

function bayChipClass(bayId: string): string {
  return props.activeBayId === bayId ? 'bay-chip is-active' : 'bay-chip';
}

function presetClass(preset: ViewPreset): string {
  return props.activePreset === preset ? 'view-preset-button is-active' : 'view-preset-button';
}

function datasetClass(size: DatasetSize): string {
  return props.datasetSize === size ? 'is-active' : '';
}

function thicknessClass(scale: 1 | 3): string {
  return props.thicknessScale === scale ? 'is-active' : '';
}

function measureClass(): string {
  return props.measureEnabled ? 'action-button is-active' : 'action-button';
}

function shipClass(shipNo: string): string {
  return props.filters.shipNo === shipNo ? 'is-active' : '';
}

function gradeClass(grade: string): string {
  return props.filters.grade === grade ? 'is-active' : '';
}

function statusClass(status: PlateStatus | ''): string {
  return (props.filters.status ?? '') === status ? 'is-active' : '';
}

function allShipClass(): string {
  return props.filters.shipNo ? '' : 'is-active';
}

function allGradeClass(): string {
  return props.filters.grade ? '' : 'is-active';
}

function allStatusClass(): string {
  return props.filters.status ? '' : 'is-active';
}

function clearShipFilter(): void {
  updateFilter({ shipNo: '' });
}

function clearGradeFilter(): void {
  updateFilter({ grade: '' });
}

function clearStatusFilter(): void {
  updateFilter({ status: '' });
}

function shipProgressStyle(weightTons: number): Record<string, string> {
  return { width: shipProgress(weightTons) };
}

function statusDotStyle(color: string): Record<string, string> {
  return { backgroundColor: color };
}

function plateClass(plateId: string): string {
  return props.selectedPlateId === plateId ? 'hit-plate-item is-active' : 'hit-plate-item';
}

function shipProgress(weightTons: number): string {
  if (props.totalWeightTons <= 0) return '0%';
  return `${Math.min((weightTons / props.totalWeightTons) * 100, 100).toFixed(1)}%`;
}
</script>

<template>
  <aside class='left-control-panel hud-panel'>
    <div class='panel-heading'>
      <div>
        <span>CONTROL CENTER</span>
        <h2>业务控制与筛选</h2>
      </div>
      <i class='heading-mark'></i>
    </div>

    <section class='control-section'>
      <h3><span>01</span>视角快速导览</h3>
      <div class='view-preset-list'>
        <button
          v-for='(preset, index) in VIEW_PRESETS'
          :key='preset.value'
          type='button'
          :class='presetClass(preset.value)'
          @click='emit(`preset`, preset.value)'
        >
          <span>0{{ index + 1 }}</span>
          <b>{{ presetLabel(preset.value) }}</b>
        </button>
      </div>

      <div class='bay-nav'>
        <div class='bay-nav-head'>
          <span>BAY 快速导航</span>
          <em>{{ bays.length }} 个 BAY</em>
        </div>
        <div v-if='bays.length' class='bay-chip-grid'>
          <button
            v-for='bay in bays'
            :key='bay.bayId'
            type='button'
            :class='bayChipClass(bay.bayId)'
            :title='bay.name || bay.bayId'
            @click='emit(`bay-focus`, bay.bayId)'
          >
            {{ bayLabel(bay) }}
          </button>
        </div>
        <div v-else class='bay-nav-empty'>暂无跨区数据</div>
      </div>
    </section>

    <section class='control-section'>
      <h3><span>02</span>压测与渲染工具箱</h3>
      <label class='control-label'>数据集规模</label>
      <div v-if='provider !== `SqlServer`' class='segmented-control'>
        <button
          type='button'
          :class='datasetClass(2000)'
          :disabled='loading'
          @click='emit(`dataset-size`, 2000)'
        >
          2,000 张（常规生产）
        </button>
        <button
          type='button'
          :class='datasetClass(10000)'
          :disabled='loading'
          @click='emit(`dataset-size`, 10000)'
        >
          10,000 张（万板实例化压测）
        </button>
      </div>
      <div v-else class='real-data-label'>真实在库全量数据</div>

      <label class='control-label'>钢板厚度视觉比例</label>
      <div class='segmented-control'>
        <button type='button' :class='thicknessClass(1)' @click='emit(`thickness-scale`, 1)'>
          1x 真实毫米比
        </button>
        <button type='button' :class='thicknessClass(3)' @click='emit(`thickness-scale`, 3)'>
          3x 增强观察比
        </button>
      </div>

      <label class='control-label'>三维空间测距</label>
      <div class='measure-row'>
        <button type='button' :class='measureClass()' @click='emit(`measure-toggle`)'>开启三维测距</button>
        <button type='button' class='action-button' @click='emit(`measure-clear`)'>清除标尺</button>
      </div>
      <div class='measure-readout'>
        <span>最新测量距离</span>
        <strong>{{ measureResult ? formatDecimal(measureResult.distanceMeters, 2) : '--' }} m</strong>
      </div>
    </section>

    <section class='control-section filter-section'>
      <h3><span>03</span>造船钢材多维筛选</h3>

      <label class='control-label' for='plate-keyword'>唯一号 / 钢印号 / 材料号</label>
      <div class='search-input-row'>
        <input
          id='plate-keyword'
          type='search'
          :value='filters.keyword ?? ``'
          placeholder='输入 UNIQ NO / 钢印号 / 材料号'
          @input='updateKeyword'
        />
        <button type='button' @click='updateFilter({ keyword: `` })'>清空</button>
      </div>

      <div class='filter-title-row'>
        <label class='control-label'>船号</label>
        <button type='button' :class='allShipClass()' @click='clearShipFilter'>全部</button>
      </div>
      <div class='ship-list'>
        <button
          v-for='ship in shipRows'
          :key='ship.shipNo'
          type='button'
          :class='shipClass(ship.shipNo)'
          @click='updateFilter({ shipNo: ship.shipNo })'
        >
          <span class='ship-row-head'>
            <b>{{ ship.shipNo }}</b>
            <em>{{ formatDecimal(ship.weightTons, 1) }} t · {{ formatInteger(ship.count) }} 张</em>
          </span>
          <span class='ship-progress'><i :style='shipProgressStyle(ship.weightTons)'></i></span>
        </button>
      </div>

      <label class='control-label'>船级材质</label>
      <div class='chip-grid'>
        <button type='button' :class='allGradeClass()' @click='clearGradeFilter'>全部</button>
        <button
          v-for='grade in gradeOptions'
          :key='grade'
          type='button'
          :class='gradeClass(grade)'
          @click='updateFilter({ grade })'
        >
          {{ grade }}
        </button>
      </div>

      <label class='control-label'>业务状态图例</label>
      <div class='status-legend'>
        <button type='button' :class='allStatusClass()' @click='clearStatusFilter'>
          <i class='status-dot status-dot-all'></i>
          <span>全部</span>
          <em>{{ formatInteger(Object.values(statusCounts).reduce((sum, count) => sum + count, 0)) }}</em>
        </button>
        <button
          v-for='[status, meta] in STATUS_OPTIONS'
          :key='status'
          type='button'
          :class='statusClass(status)'
          @click='updateFilter({ status })'
        >
          <i class='status-dot' :style='statusDotStyle(meta.color)'></i>
          <span>{{ meta.label }}</span>
          <em>{{ formatInteger(statusCounts[status]) }}</em>
        </button>
      </div>
    </section>

    <section class='control-section hit-section'>
      <h3><span>04</span>命中钢板快捷定位</h3>
      <div class='hit-summary'>
        <span>当前高亮命中</span>
        <strong>{{ formatInteger(highlightCount) }} 张</strong>
      </div>
      <div v-if='highlightedPlates.length' class='hit-list'>
        <button
          v-for='plate in highlightedPlates'
          :key='plate.plateId'
          type='button'
          :class='plateClass(plate.plateId)'
          @click='emit(`plate-focus`, plate)'
        >
          <i class='status-dot' :style='statusDotStyle(STATUS_META[plate.status].color)'></i>
          <span class='hit-plate-main'>
            <b>{{ plate.plateNo }}</b>
            <em>{{ plate.shipNo }} · {{ plate.grade }}</em>
          </span>
          <span class='hit-plate-spec'>
            <b>{{ formatPlateSpec(plate) }}</b>
            <em>{{ plate.pileId }} · 第 {{ plate.layerIndex }} 层</em>
          </span>
        </button>
      </div>
      <div v-else class='hit-empty'>当前筛选条件下没有命中钢板</div>
    </section>
  </aside>
</template>
