<script setup lang='ts'>
import { computed } from 'vue';
import type { EnginePerfStats, SyncVersionDto, YardKpiDto } from '../types/yard';
import type { ConnectionMode } from './hudConfig';
import { formatDecimal, formatInteger } from './hudConfig';

const props = defineProps<{
  kpi: YardKpiDto | null;
  perf: EnginePerfStats;
  connectionMode: ConnectionMode;
  connectionError: string;
  datasetSize: number;
  syncVersion: SyncVersionDto | null;
  autoSyncEnabled: boolean;
  syncInFlight: boolean;
}>();

const emit = defineEmits<{
  'toggle-auto-sync': [];
  'sync-now': [];
}>();

const sourceLabel = computed(() => {
  if (props.connectionMode === 'offline') return '前端离线演示模式';
  if (props.syncVersion?.provider === 'SqlServer') {
    return `SQL Server 实时库联动中 · ${props.syncVersion.databaseSummary}`;
  }
  if (props.syncVersion?.provider === 'DemoSqlite') return 'SQLite 本地双向库';
  return '正在连接数据源';
});

const sourceClass = computed(() => {
  if (props.connectionMode === 'offline') return 'connection-badge is-offline';
  if (props.syncVersion?.provider === 'SqlServer') return 'connection-badge is-sqlserver';
  if (props.syncVersion?.provider === 'DemoSqlite') return 'connection-badge is-sqlite';
  return 'connection-badge is-connecting';
});

const canWrite = computed(() => (
  props.connectionMode === 'offline' || props.syncVersion?.allowWriteBack === true
));

const writeLabel = computed(() => (canWrite.value ? '可写' : '只读保护'));

const writeClass = computed(() => (
  canWrite.value ? 'write-badge is-writable' : 'write-badge is-readonly'
));

const autoSyncSeconds = computed(() => Math.max(1, props.syncVersion?.autoSyncIntervalSeconds ?? 3));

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
      <div class='source-status-row'>
        <div :class='sourceClass' :title='connectionError || sourceLabel'>
          <i></i>
          {{ sourceLabel }}
        </div>
        <span :class='writeClass'>{{ writeLabel }}</span>
      </div>
      <div class='sync-actions'>
        <button
          type='button'
          :class='autoSyncEnabled ? `sync-toggle is-active` : `sync-toggle`'
          :aria-pressed='autoSyncEnabled'
          @click='emit(`toggle-auto-sync`)'
        >
          <span class='sync-switch'><i></i></span>
          实时自动同步（{{ autoSyncSeconds }}s）
        </button>
        <button type='button' class='sync-now-button' :disabled='syncInFlight' @click='emit(`sync-now`)'>
          {{ syncInFlight ? '同步中...' : '立即同步' }}
        </button>
      </div>
    </section>

    <section class='kpi-strip' aria-label='堆场核心 KPI'>
      <article class='kpi-card'>
        <span class='kpi-label'>在库钢板总数</span>
        <div class='kpi-value-row'>
          <strong>{{ formatInteger(kpi?.totalPlates) }}</strong>
          <em>张</em>
        </div>
        <span class='kpi-foot'>
          {{ syncVersion?.provider === 'SqlServer' ? '真实在库全量数据' : `DATASET ${formatInteger(datasetSize)}` }}
        </span>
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
