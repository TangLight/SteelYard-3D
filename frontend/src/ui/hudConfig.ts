import type { PlateRenderItemDto, PlateStatus, ViewPreset } from '../types/yard';

export type ConnectionMode = 'connecting' | 'online' | 'offline';

export interface StatusMeta {
  label: string;
  color: string;
}

export const STATUS_META: Record<PlateStatus, StatusMeta> = {
  PendingInspect: { label: '待检', color: '#f59e0b' },
  InStock: { label: '在库合格', color: '#38bdf8' },
  Pretreated: { label: '已抛丸预处理', color: '#2dd4bf' },
  ReservedWO: { label: '工单锁定待出库', color: '#fb923c' },
  Remnant: { label: '余料板', color: '#e879f9' },
};

export const STATUS_OPTIONS = Object.entries(STATUS_META) as [PlateStatus, StatusMeta][];
export const SHIP_OPTIONS = ['H8001', 'H8002', 'H8003', 'H8004'] as const;
export const GRADE_OPTIONS = ['CCS-A', 'CCS-B', 'CCS-AH36', 'CCS-DH36', 'CCS-EH36'] as const;

export const VIEW_PRESETS: { value: ViewPreset; label: string }[] = [
  { value: 'overview', label: '全厂 GIS 鸟瞰' },
  { value: 'yard_interior', label: '堆场 BIM 全景' },
  { value: 'bay_01', label: 'A跨中厚板区' },
  { value: 'bay_02', label: 'B跨预处理缓冲跨' },
  { value: 'crane_cab', label: '龙门吊司机室视角' },
];

export function formatInteger(value: number | null | undefined): string {
  return value == null ? '--' : Math.round(value).toLocaleString('zh-CN');
}

export function formatDecimal(value: number | null | undefined, digits = 1): string {
  return value == null ? '--' : value.toLocaleString('zh-CN', {
    minimumFractionDigits: digits,
    maximumFractionDigits: digits,
  });
}

export function formatPlateSpec(plate: PlateRenderItemDto): string {
  return `${formatInteger(plate.lengthMm)} × ${formatInteger(plate.widthMm)} × ${formatDecimal(plate.thicknessMm, 1)} mm`;
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '--';
  return value.replace('T', ' ').replace(/Z$/, '');
}
