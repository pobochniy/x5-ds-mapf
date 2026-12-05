import type {
  CellModel, OrderSummaryModel, ShelfModel, SkuModel, TopologyModel
} from './simulation.models';

/**
 * Представления продукта (specs/product.md, 4): чистая логика экранов «Товары»,
 * «Планограмма», «Маршруты» и экспорт. Здесь нет Angular и сетевых вызовов —
 * только расчёты по данным прогона, поэтому всё покрыто юнит-тестами
 */

/** Шаг сетки, метры (доменная константа движка — specs/simulation.md, 2) */
export const CELL_METERS = 0.6;

/** Скорость пикера с тележкой, м/с — для перевода пробега в секунды (product.md, 5) */
export const PICKER_SPEED_MPS = 1.2;

/** Столько верхних по популярности SKU считаем хитами (как на сервере) */
export const HERO_COUNT = 12;

/** Тяжёлым считаем SKU тяжелее этого, кг (как на сервере) */
export const HEAVY_KG = 1.5;

/** Типы моделей — алиасы схемы (импортируются выше по требованию) */
type Cell = CellModel;
type Shelf = ShelfModel;

// ── Товары (product.md, 4.2) ──

export interface ProductRow {
  skuId: string;
  name: string;
  category: string;
  zone: number;
  popularity: number;
  weightKg: number;
  volumeLiters: number;
  /** товар выложен на стеллаж */
  placed: boolean;
  shelfId: number | null;
  /** манхэттен-расстояние от слота до упаковки, метры */
  distanceToPackingM: number;
  /** входит в топ-12 по популярности */
  isHero: boolean;
  /** тяжёлый (≥ HEAVY_KG) */
  isHeavy: boolean;
  /** в режиме сравнения: слот отличается от «До»/«После» */
  moved: boolean;
}

/** SKU → клетка-проход его слота */
export function skuSlotMap(topology: TopologyModel): Map<string, { shelf: Shelf; facing: Cell }> {
  const map = new Map<string, { shelf: Shelf; facing: Cell }>();
  for (const shelf of topology.shelves) {
    for (const slot of shelf.slots) {
      if (slot.skuId != null) map.set(slot.skuId, { shelf, facing: slot.facing });
    }
  }

  return map;
}

function manhattan(a: Cell, b: Cell): number {
  return Math.abs(a.x - b.x) + Math.abs(a.y - b.y);
}

/**
 * Строки списка продуктов: каталог + место на полке + расстояние от упаковки.
 * `compare` — топология другой фазы: в строках помечается `moved` (переехал ли товар)
 */
export function buildProductRows(
  catalog: SkuModel[],
  topology: TopologyModel,
  compare: TopologyModel | null,
  packing: Cell | null
): ProductRow[] {
  const placed = skuSlotMap(topology);
  const other = compare == null ? null : skuSlotMap(compare);
  const heroIds = new Set(
    [...catalog].sort((a, b) => b.popularity - a.popularity || a.id.localeCompare(b.id))
      .slice(0, HERO_COUNT).map(s => s.id)
  );

  return catalog
    .map(sku => {
      const spot = placed.get(sku.id);
      const otherSpot = other?.get(sku.id);
      const distance = spot != null && packing != null
        ? manhattan(spot.facing, packing) * CELL_METERS
        : 0;
      const moved = otherSpot != null && spot != null
        && (otherSpot.facing.x !== spot.facing.x || otherSpot.facing.y !== spot.facing.y);

      return {
        skuId: sku.id,
        name: sku.name,
        category: sku.category,
        zone: sku.zone,
        popularity: sku.popularity,
        weightKg: sku.weightKg,
        volumeLiters: sku.volumeLiters,
        placed: spot != null,
        shelfId: spot?.shelf.id ?? null,
        distanceToPackingM: distance,
        isHero: heroIds.has(sku.id),
        isHeavy: sku.weightKg >= HEAVY_KG,
        moved
      };
    })
    .sort((a, b) => b.popularity - a.popularity || a.name.localeCompare(b.name));
}

// ── Маршруты (product.md, 4.3) ──

export interface RouteStepView {
  index: number;
  skuId: string;
  name: string;
  zone: number;
  facing: Cell;
  /** примерная длина сегмента от предыдущей точки, метры (манхэттен) */
  segmentM: number;
}

/**
 * Маршрут заказа как список шагов «куда идёшь и что берёшь»: слоты обхода +
 * товар на каждом.Первый сегмент — от упаковки; длины сегментов манхэттен-оценки
 */
export function buildRouteSteps(
  order: OrderSummaryModel,
  catalog: SkuModel[],
  packing: Cell | null
): RouteStepView[] {
  const byId = new Map(catalog.map(s => [s.id, s]));
  const steps: RouteStepView[] = [];
  let prev: Cell | null = packing;

  order.route.steps.forEach((step, i) => {
    const sku = byId.get(step.skuId);
    steps.push({
      index: i + 1,
      skuId: step.skuId,
      name: sku?.name ?? step.skuId,
      zone: sku?.zone ?? 0,
      facing: step.facing,
      segmentM: prev == null ? 0 : manhattan(prev, step.facing) * CELL_METERS
    });
    prev = step.facing;
  });

  return steps;
}

// ── Эффект (product.md, 4.4, 5) ──

export interface EffectBreakdown {
  /** пробег на заказ, м: до и после */
  distanceBefore: number;
  distanceAfter: number;
  deltaM: number;
  deltaPercent: number;
  /** секунды на заказ: путь = пробег / скорость */
  walkSecondsBefore: number;
  walkSecondsAfter: number;
  walkSecondsSaved: number;
  /** пропускная способность: заказов/час на пикера до и после */
  throughputBefore: number;
  throughputAfter: number;
  throughputGainPercent: number;
}

/**
 * Перевод пробега в время и пропускную способность (модель эффекта, product.md, 5).
 * Сборка заказа ≈ путь + выборка + упаковка; путь сокращается на delta, выборка и
 * упаковка — величина постоянная, поэтому пропускная способность растёт не на −20%,
 * а на ту же долю от времени, которое занимает путь
 */
export function buildEffectBreakdown(
  distanceBefore: number,
  distanceAfter: number,
  pickTimeBefore: number,
  pickTimeAfter: number
): EffectBreakdown {
  const walkBefore = distanceBefore / PICKER_SPEED_MPS;
  const walkAfter = distanceAfter / PICKER_SPEED_MPS;
  const deltaM = distanceBefore - distanceAfter;
  const deltaPercent = distanceBefore > 0 ? deltaM / distanceBefore * 100 : 0;

  // время сборки (с) ≈ путь + выборка+упаковка (постоянная часть = pickTime − путь)
  const fixedBefore = Math.max(0, pickTimeBefore - walkBefore);
  const fixedAfter = Math.max(0, pickTimeAfter - walkAfter);
  const totalBefore = walkBefore + fixedBefore;
  const totalAfter = walkAfter + fixedAfter;
  const throughputBefore = totalBefore > 0 ? 3600 / totalBefore : 0;
  const throughputAfter = totalAfter > 0 ? 3600 / totalAfter : 0;

  return {
    distanceBefore,
    distanceAfter,
    deltaM,
    deltaPercent,
    walkSecondsBefore: walkBefore,
    walkSecondsAfter: walkAfter,
    walkSecondsSaved: walkBefore - walkAfter,
    throughputBefore,
    throughputAfter,
    throughputGainPercent: throughputBefore > 0 ? (throughputAfter - throughputBefore) / throughputBefore * 100 : 0
  };
}

// ── Экспорт (product.md, 4.5) ──

function csvCell(value: string | number): string {
  const s = String(value);
  return /[",\n;]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
}

/** Планограмма как CSV: товар → место (для загрузки в WMS) */
export function exportPlanogramCsv(topology: TopologyModel, catalog: SkuModel[]): string {
  const byId = new Map(catalog.map(s => [s.id, s]));
  const rows = ['sku_id;name;zone;shelf_id;cell_x;cell_y'];
  for (const shelf of topology.shelves) {
    for (const slot of shelf.slots) {
      if (slot.skuId == null) continue;
      const sku = byId.get(slot.skuId);
      rows.push([
        csvCell(slot.skuId),
        csvCell(sku?.name ?? ''),
        csvCell(shelf.zone),
        csvCell(shelf.id),
        csvCell(slot.facing.x),
        csvCell(slot.facing.y)
      ].join(';'));
    }
  }

  return rows.join('\n');
}

/** Дельта-перестановки: что и куда переехало (бригада двигает только изменённое) */
export function exportMovesCsv(before: TopologyModel, after: TopologyModel, catalog: SkuModel[]): string {
  const beforeMap = skuSlotMap(before);
  const afterMap = skuSlotMap(after);
  const byId = new Map(catalog.map(s => [s.id, s]));
  const rows = ['sku_id;name;from_x;from_y;to_x;to_y;distance_m'];

  for (const [skuId, from] of beforeMap) {
    const to = afterMap.get(skuId);
    if (to == null) continue;
    if (from.facing.x === to.facing.x && from.facing.y === to.facing.y) continue;
    rows.push([
      csvCell(skuId),
      csvCell(byId.get(skuId)?.name ?? ''),
      csvCell(from.facing.x),
      csvCell(from.facing.y),
      csvCell(to.facing.x),
      csvCell(to.facing.y),
      csvCell((manhattan(from.facing, to.facing) * CELL_METERS).toFixed(1))
    ].join(';'));
  }

  return rows.join('\n');
}

/** Маршруты заказа как CSV: шаг → слот → товар (задание пикеру) */
export function exportRoutesCsv(order: OrderSummaryModel, catalog: SkuModel[]): string {
  const byId = new Map(catalog.map(s => [s.id, s]));
  const rows = ['step;sku_id;name;cell_x;cell_y'];
  order.route.steps.forEach((step, i) => {
    rows.push([
      csvCell(i + 1),
      csvCell(step.skuId),
      csvCell(byId.get(step.skuId)?.name ?? ''),
      csvCell(step.facing.x),
      csvCell(step.facing.y)
    ].join(';'));
  });

  return rows.join('\n');
}