import type { ApiSchema } from '../shared/api/generated/schema';

/*
 * Алиасы схем OpenAPI документа API (`npm run api:types`). Руками — только то,
 * чего на проводе нет: здесь всё приезжает с сервера, поэтому только алиасы
 */

/** Пресет топологии (спец. simulation, 2.3) */
export type SimulationPresetModel = ApiSchema<'SimulationPresetDto'>;

/** Каталог SKU (спец. simulation, 3.1) */
export type SkuModel = ApiSchema<'SkuDto'>;

/** Топология даркстора: сетка, стеллажи, упаковка (спец. simulation, 2) */
export type TopologyModel = ApiSchema<'TopologyDto'>;

/** Запрос на прогон или оптимизацию (спец. simulation, 7) */
export type SimulationRunRequestModel = ApiSchema<'SimulationRunRequestDto'>;

/** Результат прогона смены (спец. simulation, 5) */
export type SimulationRunResponseModel = ApiSchema<'SimulationRunResponseDto'>;

/** Тик треда: позиции пикеров (спец. simulation, 7) */
export type SimulationTickModel = ApiSchema<'SimulationTickDto'>;

/** Результат ре-слоттинга «До/После» (спец. simulation, 6) */
export type SimulationOptimizeResponseModel = ApiSchema<'SimulationOptimizeResponseDto'>;

/** Метрики смены (спец. simulation, 5) */
export type SimulationMetricsModel = ApiSchema<'SimulationMetricsDto'>;

/** Что рисует сцена: топология, тред прогона и тепловая карта (2D и 3D делят её) */
export interface SceneData {
  topology: TopologyModel;
  trace: SimulationTickModel[];
  heatmap: number[][];
}