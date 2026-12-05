import {
  buildEffectBreakdown, buildProductRows, buildRouteSteps, CELL_METERS,
  exportMovesCsv, exportPlanogramCsv, exportRoutesCsv
} from './simulation-views';
import type { OrderSummaryModel, ShelfModel, SkuModel, TopologyModel } from './simulation.models';

/**
 * Чистая логика вьюх продукта (specs/product.md, 4): список товаров, маршруты,
 * модель эффекта и экспорт. Без Angular и сети — только расчёты по фикстурам
 */

const catalog: SkuModel[] = [
  { id: 'milk', name: 'Молоко 1л', category: 'dairy', zone: 1, popularity: 0.30, weightKg: 1.0, volumeLiters: 1, pickTicks: 5 },
  { id: 'water', name: 'Вода 5л', category: 'drinks', zone: 0, popularity: 0.25, weightKg: 5.0, volumeLiters: 5, pickTicks: 6 },
  { id: 'bread', name: 'Хлеб', category: 'bakery', zone: 0, popularity: 0.20, weightKg: 0.4, volumeLiters: 0.5, pickTicks: 4 },
  { id: 'sugar', name: 'Сахар', category: 'grocery', zone: 0, popularity: 0.15, weightKg: 2.0, volumeLiters: 2, pickTicks: 5 }
];

const PACKING = { x: 0, y: 9 };

function shelf(id: number, x: number, y: number, slots: { x: number; y: number; sku: string | null }[]): ShelfModel {
  return {
    id, x, y, widthCells: 2, heightCells: 2, zone: 0, levels: 2,
    slots: slots.map(s => ({ facing: { x: s.x, y: s.y }, skuId: s.sku }))
  };
}

function topology(shelves: ShelfModel[]): TopologyModel {
  return { width: 10, height: 10, packingCells: [PACKING], blocks: [], bufferCells: [], doors: [], shelves };
}

/** Базовая раскладка: milk и water на полке 1, bread на полке 2, sugar не выложен */
const baseShelves = [
  shelf(1, 1, 1, [{ x: 1, y: 3, sku: 'milk' }, { x: 2, y: 3, sku: 'water' }]),
  shelf(2, 5, 1, [{ x: 5, y: 3, sku: 'bread' }, { x: 6, y: 3, sku: null }])
];

describe('buildProductRows', () => {
  it('should place products with distance to packing and flags', () => {
    const rows = buildProductRows(catalog, topology(baseShelves), null, PACKING);
    const milk = rows.find(r => r.skuId === 'milk')!;
    const sugar = rows.find(r => r.skuId === 'sugar')!;

    expect(milk.placed).toBe(true);
    expect(milk.shelfId).toBe(1);
    // манхэттен (1,3)→(0,9) = 1+6 = 7 клеток
    expect(milk.distanceToPackingM).toBeCloseTo(7 * CELL_METERS, 5);
    expect(sugar.placed).toBe(false);
    expect(sugar.shelfId).toBeNull();
  });

  it('should flag heavy products', () => {
    const rows = buildProductRows(catalog, topology(baseShelves), null, PACKING);
    expect(rows.find(r => r.skuId === 'water')!.isHeavy).toBe(true);
    expect(rows.find(r => r.skuId === 'milk')!.isHeavy).toBe(false);
  });

  it('should sort by popularity descending', () => {
    const rows = buildProductRows(catalog, topology(baseShelves), null, PACKING);
    expect(rows.map(r => r.skuId)).toEqual(['milk', 'water', 'bread', 'sugar']);
  });

  it('should mark moved products against the compare topology', () => {
    // та же полка, но water переехал на (2,5)
    const movedShelves = [
      shelf(1, 1, 1, [{ x: 1, y: 3, sku: 'milk' }, { x: 2, y: 5, sku: 'water' }]),
      shelf(2, 5, 1, [{ x: 5, y: 3, sku: 'bread' }, { x: 6, y: 3, sku: null }])
    ];
    const rows = buildProductRows(catalog, topology(movedShelves), topology(baseShelves), PACKING);
    expect(rows.find(r => r.skuId === 'water')!.moved).toBe(true);
    expect(rows.find(r => r.skuId === 'milk')!.moved).toBe(false);
  });
});

describe('buildRouteSteps', () => {
  const order: OrderSummaryModel = {
    number: 7,
    skuIds: ['milk', 'water'],
    pickTimeSeconds: 120,
    distanceMeters: 30,
    route: {
      steps: [
        { skuId: 'milk', facing: { x: 1, y: 3 } },
        { skuId: 'water', facing: { x: 2, y: 3 } }
      ]
    }
  };

  it('should build numbered steps with names and segment lengths', () => {
    const steps = buildRouteSteps(order, catalog, PACKING);
    expect(steps).toHaveLength(2);
    expect(steps[0].index).toBe(1);
    expect(steps[0].name).toBe('Молоко 1л');
    // первый сегмент — от упаковки (0,9) до (1,3): 7 клеток
    expect(steps[0].segmentM).toBeCloseTo(7 * CELL_METERS, 5);
    // второй — от (1,3) до (2,3): 1 клетка
    expect(steps[1].segmentM).toBeCloseTo(1 * CELL_METERS, 5);
    expect(steps[1].name).toBe('Вода 5л');
  });
});

describe('buildEffectBreakdown', () => {
  it('should convert travel to walk seconds and throughput gain', () => {
    // 70 м → 59 м; время сборки 160 с → 147 с
    const eff = buildEffectBreakdown(70, 59, 160, 147);
    expect(eff.deltaM).toBeCloseTo(11, 5);
    expect(eff.deltaPercent).toBeCloseTo(11 / 70 * 100, 5);
    expect(eff.walkSecondsBefore).toBeCloseTo(70 / 1.2, 5);
    expect(eff.walkSecondsSaved).toBeCloseTo(11 / 1.2, 5);
    // пропускная способность: 3600/160 → 3600/147
    expect(eff.throughputBefore).toBeCloseTo(3600 / 160, 5);
    expect(eff.throughputAfter).toBeCloseTo(3600 / 147, 5);
    expect(eff.throughputGainPercent).toBeGreaterThan(0);
  });

  it('should report zero gain when distance unchanged', () => {
    const eff = buildEffectBreakdown(70, 70, 160, 160);
    expect(eff.deltaPercent).toBe(0);
    expect(eff.throughputGainPercent).toBeCloseTo(0, 5);
  });
});

describe('export', () => {
  it('should export planogram CSV with placed products', () => {
    const csv = exportPlanogramCsv(topology(baseShelves), catalog);
    const lines = csv.split('\n');
    expect(lines[0]).toBe('sku_id;name;zone;shelf_id;cell_x;cell_y');
    // milk, water, bread выложены; sugar нет
    expect(lines).toHaveLength(4);
    expect(csv).toContain('milk');
    expect(csv).not.toContain('sugar');
  });

  it('should export only moved products as delta', () => {
    const movedShelves = [
      shelf(1, 1, 1, [{ x: 1, y: 3, sku: 'milk' }, { x: 2, y: 5, sku: 'water' }]),
      shelf(2, 5, 1, [{ x: 5, y: 3, sku: 'bread' }, { x: 6, y: 3, sku: null }])
    ];
    const csv = exportMovesCsv(topology(baseShelves), topology(movedShelves), catalog);
    const lines = csv.split('\n');
    expect(lines[0]).toBe('sku_id;name;from_x;from_y;to_x;to_y;distance_m');
    // переехал только water; milk и bread на месте
    expect(lines).toHaveLength(2);
    expect(lines[1]).toContain('water');
  });

  it('should export routes CSV', () => {
    const order: OrderSummaryModel = {
      number: 1, skuIds: ['milk'], pickTimeSeconds: 60, distanceMeters: 10,
      route: { steps: [{ skuId: 'milk', facing: { x: 1, y: 3 } }] }
    };
    const csv = exportRoutesCsv(order, catalog);
    expect(csv.split('\n')[0]).toBe('step;sku_id;name;cell_x;cell_y');
    expect(csv).toContain('Молоко 1л');
  });
});