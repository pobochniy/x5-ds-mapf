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

/** Клетка сетки: координаты в шагах по 0.6 м */
export type CellModel = ApiSchema<'CellDto'>;

/** Стеллаж: прямоугольник ячеек зоны со слотами */
export type ShelfModel = ApiSchema<'ShelfDto'>;

/** Слот стеллажа: проход и стоящий на нём SKU */
export type ShelfSlotModel = ApiSchema<'ShelfSlotDto'>;

/** Завершённый заказ: состав, время, пробег и маршрут обхода */
export type OrderSummaryModel = ApiSchema<'OrderSummaryDto'>;

/** Маршрут заказа: последовательность слотов обхода */
export type OrderRouteModel = ApiSchema<'OrderRouteDto'>;

/** Сводка «за счёт чего» оптимизация дала эффект */
export type OptimizationSummaryModel = ApiSchema<'OptimizationSummaryDto'>;

/** Запрос ИИ-объяснения результата оптимизации (числа «До/После» — с фронта) */
export type ExplainRequestModel = ApiSchema<'ExplainRequestDto'>;

/** ИИ-объяснение «До/После» — абзац живым языком (LLM или честный шаблон) */
export type ExplainResponseModel = ApiSchema<'ExplainResponseDto'>;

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