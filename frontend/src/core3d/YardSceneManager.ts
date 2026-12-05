import type {
  BayDto,
  GisFeatureCollection,
  IYardSceneController,
  PlateFilterCriteria,
  PlateRenderItemDto,
  ViewPreset,
  YardSceneCallbacks,
} from '../types/yard';

export class YardSceneManager implements IYardSceneController {
  constructor(public readonly container: HTMLElement, public readonly callbacks?: YardSceneCallbacks) {}
  loadGisZones(_geojson: GisFeatureCollection): void {}
  loadBays(_bays: BayDto[]): void {}
  setPlates(_plates: PlateRenderItemDto[]): void {}
  applyHighlightFilter(_filter: PlateFilterCriteria): number {
    return 0;
  }
  focusPlateById(_plateId: string): void {}
  flyToPreset(_preset: ViewPreset): void {}
  setThicknessScale(_scale: 1 | 3): void {}
  setMeasureMode(_enabled: boolean): void {}
  clearMeasurements(): void {}
  dispose(): void {}
}
