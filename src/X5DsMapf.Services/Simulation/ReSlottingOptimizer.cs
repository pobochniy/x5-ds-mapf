using X5DsMapf.Shared.Dto.Simulation;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Ре-слоттинг планограммы (спец. simulation, 6): целевая функция — пробег по потоку
/// заказов + штраф заторов (хиты разнесены по проходам) − бонус за склейку частых пар
/// ко-occurrence в соседние ячейки + штраф за тяжёлое далеко от упаковки.
/// Ограничение: SKU меняется только между слотами своей температурной зоны.
/// Алгоритм — отжиг обменов; честную оценку «До/После» даёт полная симуляция на том же
/// потоке заказов (<see cref="SimulationService"/>) — здесь же только быстрая прокси-модель
/// </summary>
public static class ReSlottingOptimizer
{
    /// <summary>Базовый штраф заторов; умножается на плотность пикеров (см. CongestionWeightFor)</summary>
    private const double CongestionWeightBase = 1.5;

    /// <summary>Бонус за склейку частых пар</summary>
    private const double CoBuyWeight = 0.6;

    /// <summary>Штраф за тяжёлое далеко от упаковки</summary>
    private const double HeavyWeight = 0.25;

    /// <summary>Столько верхних по популярности SKU считаются хитами</summary>
    private const int HeroCount = 12;

    /// <summary>
    /// Штраф затора масштабируется плотностью пикеров на квадратный метр: эталон —
    /// экспресс-даркстор с четырьмя пикерами (~0.0075 пикера/м²). Тесный магазин
    /// получает сильный размах хитов, просторный хаб — слабый (пробег важнее)
    /// </summary>
    private static double CongestionWeightFor(TopologyDto topology, int pickerCount)
    {
        var areaM2 = topology.Width * topology.Height * 0.36; // ячейка 0.6 м
        var density = pickerCount / Math.Max(1.0, areaM2);
        return Math.Clamp(CongestionWeightBase * density / 0.004, 0.6, 4.5);
    }

    /// <summary>
    /// Радиус затора (клетки) зависит от плотности выкладки: в тесном магазине
    /// popular-полки... топовые SKU надо разводить дальше (иначе пикеры сходятся
    /// на одном участке аллеи), в просторном — разнесение по всему залу только
    /// увеличивает пробег
    /// </summary>
    private static int CongestionRadiusFor(List<ShelfSlotDto> slots)
    {
        var placed = slots.Count(x => x.SkuId != null);
        return slots.Count > 0 && placed / (double)slots.Count > 0.5 ? 12 : 8;
    }

    /// <summary>Пара получает бонус, если ближе этого радиуса (клетки)</summary>
    private const int CoBuyRadius = 4;

    /// <summary>Заказов-выборок для прокси-оценки пробега</summary>
    private const int SampleOrders = 60;

    /// <summary>Тяжёлым считается SKU тяжелее этого (кг)</summary>
    private const double HeavyKg = 1.5;

    /// <summary>
    /// Оптимизировать раскладку «стеллаж ↔ SKU» на месте: слоты меняются SKU
    /// внутри своих температурных зон. Расстояния — точные (BFS-матрица по решётке):
    /// манхэттен в зале с комнатами и колоннами дал бы оптимизору раскладку,
    /// которая в симуляции не сбывается
    /// </summary>
    public static void Optimize(TopologyDto topology, IReadOnlyList<SimulationOrder> orders,
        int pickerCount = 4, int iterations = 10000, double? t0Probe = null, double? t1Probe = null)
    {
        var slots = topology.Shelves.SelectMany(s => s.Slots).ToList();
        var layout = new string?[slots.Count];
        for (var i = 0; i < slots.Count; i++) layout[i] = slots[i].SkuId;

        var sample = Sample(orders);
        var heroes = SkuCatalog.All
            .OrderByDescending(x => x.Popularity)
            .ThenBy(x => x.Id, StringComparer.Ordinal)
            .Take(HeroCount)
            .Select(x => x.Id)
            .ToList();
        // Затор растёт с плотностью пикеров: в тесном экспресс-дарксторе толпе
        // нужен большой размах хитов, в просторном хабе — разнесение только
        // увеличило бы пробег. Прокси-модель пикеров не видит, а симуляция душит
        var congestionRadius = (int)(CongestionRadiusFor(slots) * Math.Max(1, pickerCount / 4.0));
        var congestionWeight = CongestionWeightFor(topology, pickerCount);

        // Матрица расстояний: клетки — проходы слотов и все станции упаковки; позиции
        // слотов при оптимизации не меняются, матрица строится один раз
        var distCells = new List<CellDto>(slots.Count + topology.PackingCells.Count);
        foreach (var slot in slots)
        {
            if (GridDistances.IndexOf(distCells, slot.Facing) < 0) distCells.Add(slot.Facing);
        }

        var stations = topology.PackingCells.Count > 0
            ? topology.PackingCells
            : [new CellDto { X = 0, Y = 0 }];

        foreach (var station in stations)
        {
            if (GridDistances.IndexOf(distCells, station) < 0) distCells.Add(station);
        }

        var grid = StoreGrid.From(topology);
        var distances = GridDistances.Between(grid, distCells);
        var facingIdx = slots.Select(s => GridDistances.IndexOf(distCells, s.Facing)).ToArray();
        var stationIdx = stations.Select(s => GridDistances.IndexOf(distCells, s)).ToArray();

        var rng = new Random(12345);
        var current = layout;
        var currentCost = Cost(current, facingIdx, distances, stationIdx, sample, heroes, congestionRadius, congestionWeight);

        var best = (string?[])current.Clone();
        var bestCost = currentCost;

        // Температура — доля от стартовой стоимости: шкала прокси зависит от размера
        // зала и числа станций, фиксированные градусы когда-то делали отжиг жадным
        // спуском и он застревал в локальных оптимумах крупного плана
        var t0 = t0Probe ?? 2.0;
        var t1 = t1Probe ?? 0.02;

        for (var iter = 0; iter < iterations; iter++)
        {
            var temp = t0 * Math.Pow(t1 / t0, iter / (double)iterations);
            var move = ProposeMove(current, slots, rng);
            if (move == null) continue;

            move.Value.Apply(current);
            var newCost = Cost(current, facingIdx, distances, stationIdx, sample, heroes, congestionRadius, congestionWeight);

            if (newCost <= currentCost || rng.NextDouble() < Math.Exp((currentCost - newCost) / temp))
            {
                currentCost = newCost;
                if (newCost < bestCost)
                {
                    bestCost = newCost;
                    best = (string[]?)current.Clone();
                }
            }
            else
            {
                move.Value.Undo(current);
            }
        }

        for (var i = 0; i < slots.Count; i++) slots[i].SkuId = best[i];
    }

    /// <summary>Обмен SKU двух слотов одной температурной зоны</summary>
    private readonly record struct Move(int SlotA, int SlotB)
    {
        public void Apply(string?[] layout) => (layout[SlotA], layout[SlotB]) = (layout[SlotB], layout[SlotA]);

        public void Undo(string?[] layout) => (layout[SlotA], layout[SlotB]) = (layout[SlotB], layout[SlotA]);
    }

    private static Move? ProposeMove(string?[] layout, List<ShelfSlotDto> slots, Random rng)
    {
        var occupied = Enumerable.Range(0, layout.Length).Where(i => layout[i] != null).ToList();
        if (occupied.Count < 2) return null;

        for (var attempt = 0; attempt < 12; attempt++)
        {
            var a = occupied[rng.Next(occupied.Count)];
            var b = occupied[rng.Next(occupied.Count)];
            if (a == b) continue;

            // SKU остаётся в своей зоне: менять можно только между однозоновыми слотами
            if (ZoneOf(layout[a]) != ZoneOf(layout[b])) continue;

            return new Move(a, b);
        }

        return null;
    }

    private static int ZoneOf(string? skuId) =>
        skuId != null && SkuCatalog.ById.TryGetValue(skuId, out var sku) ? sku.Zone : -1;

    private static List<IReadOnlyList<string>> Sample(IReadOnlyList<SimulationOrder> orders)
    {
        if (orders.Count <= SampleOrders) return [.. orders.Select(o => (IReadOnlyList<string>)o.SkuIds)];

        var step = orders.Count / (double)SampleOrders;
        var sample = new List<IReadOnlyList<string>>(SampleOrders);
        for (var i = 0; i < SampleOrders; i++)
        {
            sample.Add(orders[(int)(i * step)].SkuIds);
        }

        return sample;
    }

    /// <summary>
    /// Прокси-стоимость раскладки: пробег по выборке заказов точными расстояниями
    /// (зоны цепочкой, внутри зоны — жадный сосед по матрице) + затор хитов
    /// − бонус пар + тяжёлое у упаковки. Пробег — среднее по станциям упаковки:
    /// пикеры закреплены за разными станциями, и раскладка, выгодная только первой,
    /// остальным пикерам добавила бы пробега. Микросекунды на вызов — хватает
    /// на тысячи итераций отжига
    /// </summary>
    private static double Cost(string?[] layout, int[] facingIdx, int[,] distances, int[] stationIdx,
        List<IReadOnlyList<string>> sample, List<string> heroes, int congestionRadius, double congestionWeight)
    {
        var skuSlot = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < layout.Length; i++)
        {
            if (layout[i] != null) skuSlot[layout[i]!] = i;
        }

        var travel = 0.0;
        foreach (var order in sample)
        {
            foreach (var start in stationIdx)
            {
                travel += TourLength(order, skuSlot, layout, facingIdx, distances, start);
            }
        }

        travel /= stationIdx.Length;

        var congestion = 0.0;
        for (var i = 0; i < heroes.Count; i++)
        {
            if (!skuSlot.TryGetValue(heroes[i], out var ai)) continue;
            for (var j = i + 1; j < heroes.Count; j++)
            {
                if (!skuSlot.TryGetValue(heroes[j], out var bj)) continue;
                var dist = distances[facingIdx[ai], facingIdx[bj]];
                if (dist < congestionRadius)
                {
                    congestion += (congestionRadius - dist)
                                * SkuCatalog.ById[heroes[i]].Popularity
                                * SkuCatalog.ById[heroes[j]].Popularity;
                }
            }
        }

        var coBuy = 0.0;
        foreach (var (a, b, weight) in SkuCatalog.CoOccurrences)
        {
            if (!skuSlot.TryGetValue(a, out var ai) || !skuSlot.TryGetValue(b, out var bj)) continue;
            var dist = distances[facingIdx[ai], facingIdx[bj]];
            if (dist < CoBuyRadius) coBuy += weight * (CoBuyRadius - dist);
        }

        var heavy = 0.0;
        foreach (var sku in SkuCatalog.All)
        {
            if (sku.WeightKg < HeavyKg) continue;
            if (!skuSlot.TryGetValue(sku.Id, out var idx)) continue;
            foreach (var start in stationIdx)
            {
                heavy += sku.WeightKg * distances[facingIdx[idx], start];
            }
        }

        heavy /= stationIdx.Length;

        return travel + congestionWeight * congestion - CoBuyWeight * coBuy + HeavyWeight * heavy;
    }

    /// <summary>Пробег заказа от станции <paramref name="start"/>: упаковки через слоты его SKU, зоны — в порядке цепочки</summary>
    private static double TourLength(IReadOnlyList<string> skuIds, Dictionary<string, int> skuSlot,
        string?[] layout, int[] facingIdx, int[,] distances, int start)
    {
        var stops = new List<(int FacingIdx, int Zone)>();
        foreach (var skuId in skuIds)
        {
            if (!skuSlot.TryGetValue(skuId, out var idx)) continue;
            if (layout[idx] == null) continue;
            stops.Add((facingIdx[idx], SkuCatalog.ById[skuId].Zone));
        }

        if (stops.Count == 0) return 0;

        var total = 0.0;
        var currentIdx = start;

        foreach (var zoneGroup in stops.GroupBy(s => s.Zone).OrderBy(g => g.Key))
        {
            var remaining = zoneGroup.ToList();
            while (remaining.Count > 0)
            {
                var best = 0;
                var bestDist = int.MaxValue;
                for (var i = 1; i < remaining.Count; i++)
                {
                    var d = currentIdx >= 0 ? distances[currentIdx, remaining[i].FacingIdx] : GridDistances.Unreachable;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = i;
                    }
                }

                var stop = remaining[best];
                remaining.RemoveAt(best);
                total += bestDist;
                currentIdx = stop.FacingIdx;
            }
        }

        if (currentIdx >= 0) total += distances[currentIdx, start];
        return total;
    }

    // ── Сводка «за счёт чего» (specs/product.md, 4.4) ──

    /// <summary>
    /// Разбор результата оптимизации для оператора: сколько товаров переехало,
    /// насколько ближе к упаковке оказались хиты и тяжёлое, сколько частых пар
    /// легли в соседние слоты, и крупнейшие перестановки. Считается по фактическим
    /// «До» и «После» раскладкам — честные метры, а не оценка оптимизатора
    /// </summary>
    public static OptimizationSummaryDto BuildSummary(TopologyDto before, TopologyDto after)
    {
        var packing = PackingReference(before);
        var beforeMap = SkuSlotMap(before);
        var afterMap = SkuSlotMap(after);

        var heroes = SkuCatalog.All
            .OrderByDescending(x => x.Popularity)
            .ThenBy(x => x.Id, StringComparer.Ordinal)
            .Take(HeroCount)
            .Select(x => x.Id)
            .ToHashSet(StringComparer.Ordinal);

        double heroBefore = 0, heroAfter = 0;
        double heavyBefore = 0, heavyAfter = 0;
        var heroCount = 0;
        var heavyCount = 0;
        var moves = new List<SkuMoveDto>();

        foreach (var sku in SkuCatalog.All)
        {
            if (!beforeMap.TryGetValue(sku.Id, out var bf)) continue;
            if (!afterMap.TryGetValue(sku.Id, out var af)) continue;

            var distBefore = ManhattanCells(bf, packing);
            var distAfter = ManhattanCells(af, packing);

            if (heroes.Contains(sku.Id))
            {
                heroBefore += distBefore;
                heroAfter += distAfter;
                heroCount++;
            }

            if (sku.WeightKg >= HeavyKg)
            {
                heavyBefore += distBefore;
                heavyAfter += distAfter;
                heavyCount++;
            }

            if (bf.X != af.X || bf.Y != af.Y)
            {
                moves.Add(new SkuMoveDto
                {
                    SkuId = sku.Id,
                    Name = sku.Name,
                    DistanceMovedMeters = ManhattanCells(bf, af) * PickerSimulation.CellMeters
                });
            }
        }

        var m = PickerSimulation.CellMeters;
        return new OptimizationSummaryDto
        {
            MovedSkus = moves.Count,
            HeroDistBefore = heroCount > 0 ? heroBefore / heroCount * m : 0,
            HeroDistAfter = heroCount > 0 ? heroAfter / heroCount * m : 0,
            HeavyDistBefore = heavyCount > 0 ? heavyBefore / heavyCount * m : 0,
            HeavyDistAfter = heavyCount > 0 ? heavyAfter / heavyCount * m : 0,
            CoPairsAdjacentBefore = CountAdjacentPairs(beforeMap),
            CoPairsAdjacentAfter = CountAdjacentPairs(afterMap),
            TopMoves = [.. moves.OrderByDescending(x => x.DistanceMovedMeters).Take(12)]
        };
    }

    /// <summary>SKU → клетка-проход его слота</summary>
    private static Dictionary<string, CellDto> SkuSlotMap(TopologyDto topology)
    {
        var map = new Dictionary<string, CellDto>(StringComparer.Ordinal);
        foreach (var shelf in topology.Shelves)
        {
            foreach (var slot in shelf.Slots)
            {
                if (slot.SkuId != null) map[slot.SkuId] = slot.Facing;
            }
        }

        return map;
    }

    /// <summary>Сколько частых пар ко-occurrence стоят в соседних слотах (радиус — как в бонусе)</summary>
    private static int CountAdjacentPairs(Dictionary<string, CellDto> map)
    {
        var count = 0;
        foreach (var (a, b, _) in SkuCatalog.CoOccurrences)
        {
            if (!map.TryGetValue(a, out var fa)) continue;
            if (!map.TryGetValue(b, out var fb)) continue;
            if (ManhattanCells(fa, fb) < CoBuyRadius) count++;
        }

        return count;
    }

    private static CellDto PackingReference(TopologyDto topology) =>
        topology.PackingCells.Count > 0 ? topology.PackingCells[0] : new CellDto { X = 0, Y = 0 };

    private static int ManhattanCells(CellDto a, CellDto b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
}