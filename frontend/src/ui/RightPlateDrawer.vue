<script setup lang='ts'>
import { computed } from 'vue';
import type { PlateDetailDto, PlateRenderItemDto } from '../types/yard';
import {
  formatDateTime,
  formatDecimal,
  formatInteger,
  formatPlateSpec,
  STATUS_META,
} from './hudConfig';

const props = defineProps<{
  open: boolean;
  plate: PlateRenderItemDto | null;
  detail: PlateDetailDto | null;
  loading: boolean;
  error: string;
}>();

const emit = defineEmits<{
  close: [];
}>();

const record = computed(() => props.detail ?? props.plate);
const statusMeta = computed(() => (record.value ? STATUS_META[record.value.status] : null));
const statusStyle = computed<Record<string, string>>(() => ({
  borderColor: statusMeta.value?.color ?? '#0ea5e9',
  color: statusMeta.value?.color ?? '#0ea5e9',
}));
const specText = computed(() => (record.value ? formatPlateSpec(record.value) : '--'));
const coordinateText = computed(() => (
  record.value
    ? `${formatDecimal(record.value.posX, 2)} / ${formatDecimal(record.value.posY, 3)} / ${formatDecimal(record.value.posZ, 2)}`
    : '--'
));

function drawerClass(): string {
  return props.open ? 'right-plate-drawer hud-panel is-open' : 'right-plate-drawer hud-panel';
}
</script>

<template>
  <aside :class='drawerClass()' aria-label='钢板全生命周期履历'>
    <div class='drawer-header'>
      <div>
        <span>PLATE LIFECYCLE</span>
        <h2>钢板全生命周期履历</h2>
      </div>
      <button type='button' class='drawer-close' aria-label='关闭履历抽屉' @click='emit(`close`)'>×</button>
    </div>

    <div v-if='record' class='drawer-body'>
      <section class='plate-identity'>
        <div class='plate-no-row'>
          <div>
            <span>钢板号</span>
            <strong>{{ record.plateNo }}</strong>
          </div>
          <b class='status-badge' :style='statusStyle'>{{ statusMeta?.label }}</b>
        </div>
        <span class='plate-id'>ID · {{ record.plateId }}</span>
      </section>

      <div v-if='loading' class='drawer-loading'>
        <i></i>
        正在拉取完整履历...
      </div>
      <div v-else-if='error' class='drawer-error'>{{ error }}</div>

      <section class='detail-section'>
        <h3><span>01</span>船舶与材料</h3>
        <dl class='detail-grid'>
          <div><dt>船号</dt><dd>{{ record.shipNo }}</dd></div>
          <div><dt>分段号</dt><dd>{{ record.blockNo }}</dd></div>
          <div><dt>钢级</dt><dd>{{ record.grade }}</dd></div>
          <div><dt>质保书号</dt><dd>{{ detail?.inspectionCertNo ?? '--' }}</dd></div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>02</span>精确规格</h3>
        <dl class='detail-grid'>
          <div class='detail-wide'><dt>长 × 宽 × 厚</dt><dd>{{ specText }}</dd></div>
          <div><dt>单重</dt><dd>{{ formatDecimal(record.weightTons, 3) }} t</dd></div>
          <div><dt>层号</dt><dd>第 {{ record.layerIndex }} 层</dd></div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>03</span>库位坐标</h3>
        <dl class='detail-grid'>
          <div><dt>所属垛位</dt><dd>{{ record.pileId }}</dd></div>
          <div><dt>堆叠层</dt><dd>第 {{ record.layerIndex }} 层</dd></div>
          <div class='detail-wide'><dt>三维米制坐标 X / Y / Z</dt><dd>{{ coordinateText }} m</dd></div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>04</span>质量追溯</h3>
        <dl class='detail-grid'>
          <div><dt>炉批号</dt><dd>{{ detail?.heatNo ?? '--' }}</dd></div>
          <div><dt>钢厂</dt><dd>{{ detail?.millName ?? '--' }}</dd></div>
          <div><dt>表面等级</dt><dd>{{ detail?.surfaceGrade ?? '--' }}</dd></div>
          <div><dt>入库时间</dt><dd>{{ formatDateTime(detail?.stockInTime) }}</dd></div>
          <div class='detail-wide'>
            <dt>抛丸预处理时间</dt>
            <dd>{{ formatDateTime(detail?.pretreatTime) }}</dd>
          </div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>05</span>加工去向</h3>
        <dl class='detail-grid'>
          <div class='detail-wide'><dt>关联加工工单</dt><dd>{{ detail?.workOrderNo ?? '--' }}</dd></div>
          <div class='detail-wide'><dt>下道工序去向</dt><dd>{{ detail?.nextProcess ?? '--' }}</dd></div>
        </dl>
      </section>

      <div class='drawer-footer'>
        <span>GIS + BIM TRACEABILITY</span>
        <b>{{ formatInteger(record.lengthMm) }} × {{ formatInteger(record.widthMm) }} × {{ formatDecimal(record.thicknessMm, 1) }}</b>
      </div>
    </div>

    <div v-else class='drawer-empty'>
      <i></i>
      <span>在三维场景点击钢板查看履历</span>
    </div>
  </aside>
</template>
