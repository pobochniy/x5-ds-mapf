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
    /// <summary>Штраф заторов к целевой функции</summary>
    private const double CongestionWeight = 0.5;

    /// <summary>Бонус за склейку частых пар</summary>
    private const double CoBuyWeight = 0.6;

    /// <summary>Штраф за тяжёлое далеко от упаковки</summary>
    private const double HeavyWeight = 0.15;

    /// <summary>Столько верхних по популярности SKU считаются хитами</summary>
    private const int HeroCount = 12;

    /// <summary>
    /// Радиус затора (клетки) зависит от плотности выкладки: в тесном магазине
    /// popular-полки... топовые SKU надо разводить дальше (иначе пикеры сходятся
    /// на одном участке аллеи), в просторном — разнесение по всему залу только
    /// увеличивает пробег
    /// </summary>
    private static int CongestionRadiusFor(List<ShelfSlotDto> slots)
    {
        var placed = slots.Count(x => x.SkuId != null);
        return slots.Count > 0 && placed / (double)slots.Count > 0.5 ? 8 : 5;
    }

    /// <summary>Пара получает бонус, если ближе этого радиуса (клетки)</summary>
    private const int CoBuyRadius = 4;

    /// <summary>Заказов-выборок для прокси-оценки пробега</summary>
    private const int SampleOrders = 60;

    /// <summary>Тяжёлым считается SKU тяжелее этого (кг)</summary>
    private const double HeavyKg = 1.5;

    /// <summary>
    /// Оптимизировать раскладку «стеллаж ↔ SKU» на месте: слоты меняются SKU
    /// внутри своих температурных зон
    /// </summary>
    public static void Optimize(TopologyDto topology, IReadOnlyList<SimulationOrder> orders, int iterations = 3000)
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
        var congestionRadius = CongestionRadiusFor(slots);

        var rng = new Random(12345);
        var current = layout;
        var currentCost = Cost(current, slots, topology.Packing, sample, heroes, congestionRadius);

        var best = (string?[])current.Clone();
        var bestCost = currentCost;

        const double t0 = 2.0;
        const double t1 = 0.02;

        for (var iter = 0; iter < iterations; iter++)
        {
            var temp = t0 * Math.Pow(t1 / t0, iter / (double)iterations);
            var move = ProposeMove(current, slots, rng);
            if (move == null) continue;

            move.Value.Apply(current);
            var newCost = Cost(current, slots, topology.Packing, sample, heroes, congestionRadius);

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
    /// Прокси-стоимость раскладки: пробег по выборке заказов (манхэттен от упаковки,
    /// зоны цепочкой, внутри зоны — жадный сосед) + затор хитов − бонус пар
    /// + тяжёлое у упаковки. Микросекунды на вызов — хватает на тысячи итераций отжига
    /// </summary>
    private static double Cost(string?[] layout, List<ShelfSlotDto> slots, CellDto packing,
        List<IReadOnlyList<string>> sample, List<string> heroes, int congestionRadius)
    {
        var skuSlot = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < layout.Length; i++)
        {
            if (layout[i] != null) skuSlot[layout[i]!] = i;
        }

        var travel = 0.0;
        foreach (var order in sample)
        {
            travel += TourLength(order, slots, skuSlot, layout, packing);
        }

        var congestion = 0.0;
        for (var i = 0; i < heroes.Count; i++)
        {
            if (!skuSlot.TryGetValue(heroes[i], out var ai)) continue;
            for (var j = i + 1; j < heroes.Count; j++)
            {
                if (!skuSlot.TryGetValue(heroes[j], out var bj)) continue;
                var dist = Distance(slots[ai].Facing, slots[bj].Facing);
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
            var dist = Distance(slots[ai].Facing, slots[bj].Facing);
            if (dist < CoBuyRadius) coBuy += weight * (CoBuyRadius - dist);
        }

        var heavy = 0.0;
        foreach (var sku in SkuCatalog.All)
        {
            if (sku.WeightKg < HeavyKg) continue;
            if (!skuSlot.TryGetValue(sku.Id, out var idx)) continue;
            heavy += sku.WeightKg * Distance(slots[idx].Facing, packing);
        }

        return travel + CongestionWeight * congestion - CoBuyWeight * coBuy + HeavyWeight * heavy;
    }

    /// <summary>Пробег заказа: упаковки через слоты его SKU, зоны — в порядке цепочки</summary>
    private static double TourLength(IReadOnlyList<string> skuIds, List<ShelfSlotDto> slots,
        Dictionary<string, int> skuSlot, string?[] layout, CellDto packing)
    {
        var stops = new List<(CellDto Facing, int Zone)>();
        foreach (var skuId in skuIds)
        {
            if (!skuSlot.TryGetValue(skuId, out var idx)) continue;
            if (layout[idx] == null) continue;
            stops.Add((slots[idx].Facing, SkuCatalog.ById[skuId].Zone));
        }

        if (stops.Count == 0) return 0;

        var total = 0.0;
        var x = packing.X;
        var y = packing.Y;

        foreach (var zoneGroup in stops.GroupBy(s => s.Zone).OrderBy(g => g.Key))
        {
            var remaining = zoneGroup.ToList();
            while (remaining.Count > 0)
            {
                var best = 0;
                for (var i = 1; i < remaining.Count; i++)
                {
                    if (Manhattan(remaining[i].Facing, x, y) < Manhattan(remaining[best].Facing, x, y)) best = i;
                }

                var stop = remaining[best];
                remaining.RemoveAt(best);
                total += Manhattan(stop.Facing, x, y);
                x = stop.Facing.X;
                y = stop.Facing.Y;
            }
        }

        total += Manhattan((x, y), packing);
        return total;
    }

    private static int Manhattan(CellDto a, int x, int y) => Math.Abs(a.X - x) + Math.Abs(a.Y - y);

    private static int Manhattan((int X, int Y) a, CellDto b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    private static int Distance(CellDto a, CellDto b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
}