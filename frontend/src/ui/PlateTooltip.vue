<script setup lang='ts'>
import { computed } from 'vue';
import type { PlateRenderItemDto } from '../types/yard';
import { formatPlateSpec, STATUS_META } from './hudConfig';

const props = defineProps<{
  plate: PlateRenderItemDto | null;
  x: number;
  y: number;
  visible: boolean;
}>();

const positionStyle = computed<Record<string, string>>(() => ({
  left: `${props.x}px`,
  top: `${props.y}px`,
}));

const statusColor = computed(() => (props.plate ? STATUS_META[props.plate.status].color : '#0ea5e9'));
const statusStyle = computed<Record<string, string>>(() => ({ backgroundColor: statusColor.value }));
</script>

<template>
  <div v-if='visible && plate' class='plate-tooltip' :style='positionStyle'>
    <div class='tooltip-head'>
      <i :style='statusStyle'></i>
      <strong>{{ plate.plateNo }}</strong>
    </div>
    <dl>
      <div><dt>船号</dt><dd>{{ plate.shipNo }}</dd></div>
      <div><dt>规格</dt><dd>{{ formatPlateSpec(plate) }}</dd></div>
      <div><dt>层号</dt><dd>第 {{ plate.layerIndex }} 层 · {{ plate.pileId }}</dd></div>
    </dl>
  </div>
</template>
