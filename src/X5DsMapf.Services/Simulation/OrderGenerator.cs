namespace X5DsMapf.Services.Simulation;

/// <summary>Заказ в потоке: номер, список SKU и тик прихода (спец. simulation, 3.2)</summary>
public sealed class SimulationOrder
{
    public int Number { get; init; }

    public IReadOnlyList<string> SkuIds { get; init; } = [];

    /// <summary>Тик, с которого заказ ждёт пикера</summary>
    public long ArriveAtTick { get; init; }
}

/// <summary>
/// Генератор потока заказов (спец. simulation, 3.2): первый SKU — по весу популярности
/// (Парето), остальные — через связи матрицы совместных покупок и по популярности;
/// детерминирован по семени. «Час пик» — middle-окно потока, в котором плотность
/// прихода выше в <paramref name="rushHourFactor"/> раз
/// </summary>
public sealed class OrderGenerator
{
    private const int MinItems = 3;
    private const int MaxItems = 11;

    /// <summary>Базовый интервал между заказами: 90 тиков = 45 секунд</summary>
    private const long BaseIntervalTicks = 90;

    /// <summary>Доля заказов часа пика в потоке</summary>
    private const double RushShare = 0.4;

    /// <summary>Заказ тяжелее полутора тележек не бывает: остаток доедет второй поездкой</summary>
    private const double CartOverflowFactor = 1.6;

    /// <summary>Заказ «впрок» — 20–45 позиций (Впрок/Перекрёсток: средний 27 кг, 40+ позиций)</summary>
    private const int StockupMinItems = 20;
    private const int StockupMaxItems = 45;

    private static readonly Lazy<double[]> _popularityPrefix = new(BuildPopularityPrefix);
    private static readonly Lazy<IReadOnlyDictionary<string, List<(string SkuId, double Weight)>>> _neighbors =
        new(BuildNeighbors);

    /// <summary>
    /// Поток заказов (спец. simulation, 3.2). <paramref name="stockupShare"/> — доля
    /// крупных заказов «впрок» в потоке: остальное — экспресс-корзины на пару десятков
    /// позиций. Семя делает поток детерминированным: «До» и «После» сравниваются на нём
    /// </summary>
    public static List<SimulationOrder> Generate(int count, int seed, double rushHourFactor,
        double stockupShare = 0)
    {
        if (count <= 0) return [];

        var rng = new Random(seed);
        var orders = new List<SimulationOrder>(count);
        var tick = 0L;

        var rushFrom = (int)(count * (1 - RushShare) / 2);
        var rushTo = (int)(count * (1 + RushShare) / 2);

        for (var i = 0; i < count; i++)
        {
            var stockup = rng.NextDouble() < stockupShare;
            orders.Add(new SimulationOrder
            {
                Number = i + 1,
                SkuIds = SampleOrder(rng, stockup),
                ArriveAtTick = tick
            });

            var inRush = i >= rushFrom && i < rushTo;
            var rate = inRush ? Math.Max(1.0, rushHourFactor) : 1.0;
            tick += (long)Math.Round(BaseIntervalTicks / rate * (0.6 + rng.NextDouble() * 0.8));
        }

        return orders;
    }

    /// <summary>
    /// Заказ: первый SKU по популярности, остальные ко-occurrence и популярностью.
    /// Экспресс — 3–11 позиций, «впрок» — 20–45 (спец. simulation, 3.2)
    /// </summary>
    private static List<string> SampleOrder(Random rng, bool stockup)
    {
        var chosen = new HashSet<string>();
        var first = SampleByPopularity(rng);
        chosen.Add(first);

        var target = stockup
            ? StockupMinItems + rng.Next(StockupMaxItems - StockupMinItems + 1)
            : MinItems + rng.Next(MaxItems - MinItems + 1);
        var guard = 0;
        while (chosen.Count < target && guard++ < 80)
        {
            var roll = rng.NextDouble();
            if (roll < 0.5 && _neighbors.Value.TryGetValue(first, out var near) && near.Count > 0)
            {
                chosen.Add(SampleWeighted(rng, near));
            }
            else if (roll < 0.7 && chosen.Count > 1)
            {
                // друг из уже выбранного — заказ растёт «волной» вокруг якоря
                var anchor = chosen.ElementAt(rng.Next(chosen.Count));
                if (_neighbors.Value.TryGetValue(anchor, out var anchorNear) && anchorNear.Count > 0)
                {
                    chosen.Add(SampleWeighted(rng, anchorNear));
                    continue;
                }
            }

            if (chosen.Count < target)
            {
                chosen.Add(SampleByPopularity(rng));
            }
        }

        return TrimToCart(chosen);
    }

    /// <summary>
    /// Заказ не должен быть тяжелее <see cref="CartOverflowFactor"/> тележек:
    /// лишнее — самые непопулярные SKU. Вторая поездка при перегрузе — правило
    /// весогабаритного ограничения (спец. simulation, 4.4)
    /// </summary>
    private static List<string> TrimToCart(HashSet<string> chosen)
    {
        var items = chosen.ToList();
        var byPopularity = items
            .OrderBy(id => SkuCatalog.ById[id].Popularity)
            .ToList();

        while (items.Count > 2)
        {
            var kg = items.Sum(id => SkuCatalog.ById[id].WeightKg);
            var liters = items.Sum(id => SkuCatalog.ById[id].VolumeLiters);
            if (kg <= SkuCatalog.CartCapacityKg * CartOverflowFactor &&
                liters <= SkuCatalog.CartCapacityLiters * CartOverflowFactor)
            {
                break;
            }

            var victim = byPopularity.First();
            byPopularity.RemoveAt(0);
            items.Remove(victim);
        }

        return items;
    }

    private static string SampleByPopularity(Random rng)
    {
        var prefix = _popularityPrefix.Value;
        var threshold = rng.NextDouble() * prefix[^1];
        var index = Array.BinarySearch(prefix, threshold);
        if (index < 0) index = ~index;
        if (index >= prefix.Length) index = prefix.Length - 1;
        return SkuCatalog.All[index].Id;
    }

    private static string SampleWeighted(Random rng, List<(string SkuId, double Weight)> items)
    {
        var total = items.Sum(x => x.Weight);
        var threshold = rng.NextDouble() * total;
        var acc = 0.0;
        foreach (var (skuId, weight) in items)
        {
            acc += weight;
            if (acc >= threshold) return skuId;
        }

        return items[^1].SkuId;
    }

    private static double[] BuildPopularityPrefix()
    {
        var prefix = new double[SkuCatalog.All.Count];
        var acc = 0.0;
        for (var i = 0; i < prefix.Length; i++)
        {
            acc += SkuCatalog.All[i].Popularity;
            prefix[i] = acc;
        }

        return prefix;
    }

    /// <summary>Соседи SKU: явные пары ко-occurrence плюс слабая связность категорий</summary>
    private static IReadOnlyDictionary<string, List<(string SkuId, double Weight)>> BuildNeighbors()
    {
        var map = new Dictionary<string, List<(string, double)>>();

        void Add(string a, string b, double weight)
        {
            if (!SkuCatalog.ById.ContainsKey(a) || !SkuCatalog.ById.ContainsKey(b) || a == b) return;
            if (!map.TryGetValue(a, out var listA)) map[a] = listA = [];
            if (!map.TryGetValue(b, out var listB)) map[b] = listB = [];
            listA.Add((b, weight));
            listB.Add((a, weight));
        }

        foreach (var (a, b, weight) in SkuCatalog.CoOccurrences)
        {
            Add(a, b, weight);
        }

        // категорийная близость: внутри одной категории SKU связаны слабо —
        // заказ иногда собирает «ещё что-нибудь из полки»
        var byCategory = SkuCatalog.All.GroupBy(x => x.Category);
        foreach (var category in byCategory)
        {
            var members = category.Select(x => x.Id).ToList();
            for (var i = 0; i < members.Count; i++)
            {
                for (var j = i + 1; j < members.Count; j++)
                {
                    Add(members[i], members[j], SkuCatalog.CategoryAffinity);
                }
            }
        }

        return map;
    }
}