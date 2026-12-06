<script setup lang='ts'>
import { computed } from 'vue';
import type { EnginePerfStats, YardKpiDto } from '../types/yard';
import type { ConnectionMode } from './hudConfig';
import { formatDecimal, formatInteger } from './hudConfig';

const props = defineProps<{
  kpi: YardKpiDto | null;
  perf: EnginePerfStats;
  connectionMode: ConnectionMode;
  connectionError: string;
  datasetSize: number;
}>();

const connectionLabel = computed(() => {
  if (props.connectionMode === 'online') return 'C# WebAPI 实时联机';
  if (props.connectionMode === 'offline') return '离线演示数据模式';
  return '正在连接 C# WebAPI';
});

const connectionClass = computed(() => `connection-badge is-${props.connectionMode}`);

const occupancyPercent = computed(() => {
  if (!props.kpi) return null;
  const rate = props.kpi.pileOccupancyRate;
  return rate <= 1 && props.kpi.occupiedPiles > 1 ? rate * 100 : rate;
});
</script>

<template>
  <header class='top-kpi-header hud-panel'>
    <section class='brand-block'>
      <div class='brand-kicker'>
        <span class='signal-dot'></span>
        DIGITAL TWIN · GIS + BIM
      </div>
      <h1>智造船厂 · 钢材堆场 GIS+BIM 数字孪生系统 <span>(SteelYard-3D)</span></h1>
      <div :class='connectionClass' :title='connectionError || connectionLabel'>
        <i></i>
        {{ connectionLabel }}
      </div>
    </section>

    <section class='kpi-strip' aria-label='堆场核心 KPI'>
      <article class='kpi-card'>
        <span class='kpi-label'>在库钢板总数</span>
        <div class='kpi-value-row'>
          <strong>{{ formatInteger(kpi?.totalPlates) }}</strong>
          <em>张</em>
        </div>
        <span class='kpi-foot'>DATASET {{ formatInteger(datasetSize) }}</span>
      </article>

      <article class='kpi-card'>
        <span class='kpi-label'>库存总重</span>
        <div class='kpi-value-row'>
          <strong>{{ formatDecimal(kpi?.totalWeightTons, 1) }}</strong>
          <em>吨</em>
        </div>
        <span class='kpi-foot'>STEEL INVENTORY</span>
      </article>

      <article class='kpi-card'>
        <span class='kpi-label'>垛位占用率</span>
        <div class='kpi-value-row'>
          <strong>{{ formatDecimal(occupancyPercent, 1) }}</strong>
          <em>%</em>
        </div>
        <span class='kpi-foot'>
          {{ formatInteger(kpi?.occupiedPiles) }} / {{ formatInteger(kpi?.totalPiles) }} 垛位
        </span>
      </article>

      <article class='kpi-card kpi-flow-card'>
        <span class='kpi-label'>今日出入库节拍</span>
        <div class='flow-grid'>
          <div>
            <strong>{{ formatInteger(kpi?.todayFlow.preStockIn) }}</strong>
            <span>预入库</span>
          </div>
          <div>
            <strong>{{ formatInteger(kpi?.todayFlow.pretreated) }}</strong>
            <span>已预处理</span>
          </div>
          <div>
            <strong>{{ formatInteger(kpi?.todayFlow.outboundCutting) }}</strong>
            <span>切割出库</span>
          </div>
          <div>
            <strong>{{ formatInteger(kpi?.todayFlow.remnantReturn) }}</strong>
            <span>余料回库</span>
          </div>
        </div>
      </article>
    </section>

    <section class='perf-monitor' aria-label='图形性能监控'>
      <div class='perf-title-row'>
        <span>RENDER PERFORMANCE</span>
        <b>INSTANCED</b>
      </div>
      <div class='perf-grid'>
        <div class='perf-cell'>
          <span>FPS</span>
          <strong>{{ formatInteger(perf.fps) }}</strong>
        </div>
        <div class='perf-cell perf-featured'>
          <span>DRAWCALLS</span>
          <strong>{{ formatInteger(perf.drawCalls) }}</strong>
          <small>万板实例化</small>
        </div>
        <div class='perf-cell'>
          <span>TRIANGLES</span>
          <strong>{{ formatInteger(perf.triangles) }}</strong>
        </div>
        <div class='perf-cell perf-plates'>
          <span>VISIBLE / TOTAL PLATES</span>
          <strong>{{ formatInteger(perf.visiblePlates) }} / {{ formatInteger(perf.totalPlates) }}</strong>
        </div>
      </div>
    </section>
  </header>
</template>
