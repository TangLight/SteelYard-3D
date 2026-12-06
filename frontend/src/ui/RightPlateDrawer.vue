<script setup lang='ts'>
import { computed, ref } from 'vue';
import type {
  BayDto,
  MovePlateRequestDto,
  PlateDetailDto,
  PlateRenderItemDto,
} from '../types/yard';
import {
  formatDateTime,
  formatDecimal,
  formatInteger,
  STATUS_META,
} from './hudConfig';

interface MoveTarget {
  pileId: string;
  bay: string;
  area: string;
  location: string;
}

const props = defineProps<{
  open: boolean;
  plate: PlateRenderItemDto | null;
  detail: PlateDetailDto | null;
  loading: boolean;
  error: string;
  bays: BayDto[];
  target: MoveTarget;
  pilePickMode: boolean;
  moveLoading: boolean;
  moveError: string;
  canWriteBack: boolean;
}>();

const emit = defineEmits<{
  close: [];
  'target-change': [patch: Partial<MoveTarget>];
  'pile-pick-toggle': [];
  'move-plate': [payload: MovePlateRequestDto];
}>();

const operatorName = ref('三维调度员');
const remark = ref('三维可视化移垛');

const record = computed(() => props.detail ?? props.plate);
const statusMeta = computed(() => (record.value ? STATUS_META[record.value.status] : null));
const statusStyle = computed<Record<string, string>>(() => ({
  borderColor: statusMeta.value?.color ?? '#0ea5e9',
  color: statusMeta.value?.color ?? '#0ea5e9',
}));
const allPiles = computed(() => props.bays.flatMap((bay) => bay.piles));
const bayOptions = computed(() => uniqueSorted(allPiles.value.map((pile) => pile.bay)));
const areaOptions = computed(() => uniqueSorted(
  allPiles.value
    .filter((pile) => !props.target.bay || pile.bay === props.target.bay)
    .map((pile) => pile.area),
));
const locationOptions = computed(() => uniqueSorted(
  allPiles.value
    .filter((pile) => (
      (!props.target.bay || pile.bay === props.target.bay)
      && (!props.target.area || pile.area === props.target.area)
    ))
    .map((pile) => pile.location),
));
const selectedPile = computed(() => allPiles.value.find((pile) => pile.pileId === props.target.pileId) ?? null);
const canSubmitMove = computed(() => (
  Boolean(selectedPile.value)
  && props.canWriteBack
  && !props.moveLoading
));
const moveHistory = computed(() => props.detail?.moveHistory ?? []);

function uniqueSorted(values: string[]): string[] {
  return [...new Set(values.filter((value) => value !== ''))].sort((left, right) => left.localeCompare(right));
}

function display(value: string | number | boolean | null | undefined): string {
  if (value === null || value === undefined || value === '') return '--';
  return String(value);
}

function materialCategory(): string {
  const isStp = props.detail?.isStp;
  const plateType = record.value?.plateType;
  if (isStp && plateType) return `${isStp} / ${plateType}`;
  return display(isStp ?? plateType);
}

function plateDimensions(): string {
  if (!record.value) return '--';
  return `${formatDecimal(record.value.thicknessMm, 1)} × ${formatInteger(record.value.widthMm)} × ${formatInteger(record.value.lengthMm)} mm`;
}

function selectValue(event: Event): string {
  return (event.target as HTMLSelectElement).value;
}

function selectBay(event: Event): void {
  emit('target-change', { pileId: '', bay: selectValue(event), area: '', location: '' });
}

function selectArea(event: Event): void {
  emit('target-change', { pileId: '', area: selectValue(event), location: '' });
}

function selectLocation(event: Event): void {
  const location = selectValue(event);
  const pile = allPiles.value.find((item) => (
    item.bay === props.target.bay
    && item.area === props.target.area
    && item.location === location
  ));
  emit('target-change', {
    pileId: pile?.pileId ?? '',
    bay: pile?.bay ?? props.target.bay,
    area: pile?.area ?? props.target.area,
    location: pile?.location ?? location,
  });
}

function submitMove(): void {
  const pile = selectedPile.value;
  if (!pile || !canSubmitMove.value) return;

  emit('move-plate', {
    targetPileId: pile.pileId,
    toBay: pile.bay,
    toArea: pile.area,
    toLocation: pile.location,
    operatorName: operatorName.value.trim() || '三维调度员',
    remark: remark.value.trim() || '三维可视化移垛',
  });
}

function drawerClass(): string {
  return props.open ? 'right-plate-drawer hud-panel is-open' : 'right-plate-drawer hud-panel';
}
</script>

<template>
  <aside :class='drawerClass()' aria-label='钢材真实字段履历与三维移垛控制台'>
    <div class='drawer-header'>
      <div>
        <span>STEEL SYSTEM · INVENTORY / BOM / ASSEMBLY</span>
        <h2>钢材全字段履历 · 三维移垛</h2>
      </div>
      <button type='button' class='drawer-close' aria-label='关闭履历抽屉' @click='emit(`close`)'>×</button>
    </div>

    <div v-if='record' class='drawer-body'>
      <section class='plate-identity'>
        <div class='plate-no-row'>
          <div>
            <span>UNIQ NO</span>
            <strong>{{ record.uniqNo }}</strong>
          </div>
          <b class='status-badge' :style='statusStyle'>{{ statusMeta?.label }}</b>
        </div>
        <span class='plate-id'>PLATE ID · {{ record.plateId }}</span>
      </section>

      <div v-if='loading' class='drawer-loading'>
        <i></i>
        正在拉取钢材系统完整履历...
      </div>
      <div v-else-if='error' class='drawer-error'>{{ error }}</div>

      <section class='detail-section'>
        <h3><span>01</span>基础标识</h3>
        <dl class='detail-grid'>
          <div><dt>UNIQ NO</dt><dd>{{ display(record.uniqNo) }}</dd></div>
          <div><dt>材料编号 PatNo</dt><dd>{{ display(record.patNo) }}</dd></div>
          <div><dt>钢印号 BatchNo</dt><dd>{{ display(record.batchNo) }}</dd></div>
          <div><dt>原库状态</dt><dd>{{ display(record.rawStatus) }}</dd></div>
          <div class='detail-wide'><dt>资材区分 ISSTP / PlateType</dt><dd>{{ materialCategory() }}</dd></div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>02</span>船舶与分段</h3>
        <dl class='detail-grid'>
          <div><dt>船号</dt><dd>{{ display(record.shipNo) }}</dd></div>
          <div><dt>工程号</dt><dd>{{ display(detail?.projectNo) }}</dd></div>
          <div><dt>分段号</dt><dd>{{ display(record.blockNo) }}</dd></div>
          <div><dt>源船号</dt><dd>{{ display(detail?.sourceShip) }}</dd></div>
          <div class='detail-wide'><dt>分段描述</dt><dd>{{ display(detail?.assDsc) }}</dd></div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>03</span>规格与质量</h3>
        <dl class='detail-grid'>
          <div class='detail-wide'><dt>厚 × 宽 × 长</dt><dd>{{ plateDimensions() }}</dd></div>
          <div><dt>重量</dt><dd>{{ formatDecimal(record.weightKg, 1) }} kg</dd></div>
          <div><dt>折算重量</dt><dd>{{ formatDecimal(record.weightTons, 3) }} t</dd></div>
          <div><dt>船级 CLSCD</dt><dd>{{ display(record.clscd) }}</dd></div>
          <div><dt>材质 ITQLT</dt><dd>{{ display(record.itqlt) }}</dd></div>
          <div><dt>炉批号</dt><dd>{{ display(detail?.heatNo) }}</dd></div>
          <div><dt>质保书号</dt><dd>{{ display(detail?.inspectionCertNo) }}</dd></div>
          <div><dt>质检结果</dt><dd>{{ display(detail?.surfaceGrade) }}</dd></div>
          <div><dt>钢厂 / 供应商</dt><dd>{{ display(detail?.millName) }}</dd></div>
          <div><dt>车船号</dt><dd>{{ display(detail?.carNo) }}</dd></div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>04</span>库位四元组</h3>
        <dl class='detail-grid'>
          <div class='detail-wide'><dt>厂区</dt><dd>{{ display(detail?.yardName) }}</dd></div>
          <div><dt>BAY</dt><dd>{{ display(record.bay) }}</dd></div>
          <div><dt>AREA</dt><dd>{{ display(record.area) }}</dd></div>
          <div><dt>LOCATION</dt><dd>{{ display(record.location) }}</dd></div>
          <div><dt>LAYER</dt><dd>第 {{ record.layerIndex }} 层</dd></div>
          <div class='detail-wide'><dt>库区类型</dt><dd>{{ display(detail?.layoutType) }}</dd></div>
        </dl>
      </section>

      <section class='detail-section'>
        <h3><span>05</span>取材与计划</h3>
        <dl class='detail-grid'>
          <div><dt>套料板号</dt><dd>{{ display(detail?.nestId) }}</dd></div>
          <div><dt>加工工单</dt><dd>{{ display(detail?.workOrderNo) }}</dd></div>
          <div><dt>切割方式</dt><dd>{{ display(detail?.cuttingType) }}</dd></div>
          <div><dt>切割工位</dt><dd>{{ display(detail?.cuttingStation) }}</dd></div>
          <div><dt>流向</dt><dd>{{ display(detail?.flow) }}</dd></div>
          <div><dt>最近移动时间</dt><dd>{{ formatDateTime(detail?.moveDate) }}</dd></div>
          <div class='detail-wide'><dt>计划移动时间</dt><dd>{{ formatDateTime(detail?.moveDatePlanTime) }}</dd></div>
          <div class='detail-wide'><dt>库存备注</dt><dd>{{ display(detail?.invRemark) }}</dd></div>
          <div class='detail-wide'><dt>取材备注</dt><dd>{{ display(detail?.bomRemark) }}</dd></div>
        </dl>
      </section>

      <section class='detail-section move-console-section'>
        <h3><span>06</span>双向联动 · 三维移垛操作台</h3>
        <div class='move-target-grid'>
          <label>
            <span>目标 BAY</span>
            <select :value='target.bay' :disabled='moveLoading' @change='selectBay'>
              <option value=''>选择 BAY</option>
              <option v-for='bay in bayOptions' :key='bay' :value='bay'>{{ bay }}</option>
            </select>
          </label>
          <label>
            <span>目标 AREA</span>
            <select :value='target.area' :disabled='moveLoading || !target.bay' @change='selectArea'>
              <option value=''>选择 AREA</option>
              <option v-for='area in areaOptions' :key='area' :value='area'>{{ area }}</option>
            </select>
          </label>
          <label>
            <span>目标 LOCATION</span>
            <select :value='target.location' :disabled='moveLoading || !target.area' @change='selectLocation'>
              <option value=''>选择 LOCATION</option>
              <option v-for='location in locationOptions' :key='location' :value='location'>{{ location }}</option>
            </select>
          </label>
        </div>

        <button
          type='button'
          :class='pilePickMode ? `pile-pick-button is-active` : `pile-pick-button`'
          :disabled='moveLoading'
          @click='emit(`pile-pick-toggle`)'
        >
          {{ pilePickMode ? '正在点选目标堆位，请点击三维场景' : '在三维场景点选目标堆位' }}
        </button>

        <div class='move-input-grid'>
          <label>
            <span>操作人</span>
            <input v-model='operatorName' type='text' maxlength='50' :disabled='moveLoading' />
          </label>
          <label>
            <span>移垛备注</span>
            <input v-model='remark' type='text' maxlength='200' :disabled='moveLoading' />
          </label>
        </div>

        <div class='move-target-summary'>
          <span>目标堆位</span>
          <b>{{ selectedPile ? `${selectedPile.bay} / ${selectedPile.area} / ${selectedPile.location}` : '尚未选择' }}</b>
        </div>
        <div v-if='!canWriteBack' class='move-readonly-note'>当前数据源为只读保护，移垛写回已禁用。</div>
        <div v-if='moveError' class='drawer-error move-error'>{{ moveError }}</div>
        <button type='button' class='move-submit-button' :disabled='!canSubmitMove' @click='submitMove'>
          {{ moveLoading ? '正在写回数据库...' : '确认移垛并写回数据库' }}
        </button>
      </section>

      <section class='detail-section history-section'>
        <h3><span>07</span>移动历史履历 HistoryMove</h3>
        <div v-if='moveHistory.length > 0' class='history-timeline'>
          <article v-for='item in moveHistory' :key='item.id' class='history-item'>
            <i></i>
            <div class='history-content'>
              <div class='history-route'>
                <span>{{ item.fromBay }}-{{ item.fromArea }}-{{ item.fromLocation }}（第 {{ item.fromLayer }} 层）</span>
                <b>→</b>
                <span>{{ item.toBay }}-{{ item.toArea }}-{{ item.toLocation }}（第 {{ item.toLayer }} 层）</span>
              </div>
              <dl>
                <div><dt>操作时间</dt><dd>{{ formatDateTime(item.operateTime) }}</dd></div>
                <div><dt>操作人</dt><dd>{{ display(item.moveUser) }}</dd></div>
                <div><dt>客户端</dt><dd>{{ display(item.programType) }}</dd></div>
                <div class='detail-wide'><dt>备注</dt><dd>{{ display(item.remark) }}</dd></div>
              </dl>
            </div>
          </article>
        </div>
        <div v-else class='history-empty'>暂无移库历史记录</div>
      </section>

      <div class='drawer-footer'>
        <span>GIS + BIM TRACEABILITY</span>
        <b>{{ formatInteger(record.lengthMm) }} × {{ formatInteger(record.widthMm) }} × {{ formatDecimal(record.thicknessMm, 1) }}</b>
      </div>
    </div>

    <div v-else class='drawer-empty'>
      <i></i>
      <span>在三维场景点击钢板查看真实履历</span>
    </div>
  </aside>
</template>
