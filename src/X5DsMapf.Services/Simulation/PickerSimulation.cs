using X5DsMapf.Shared.Dto.Simulation;
using X5DsMapf.Shared.Enums;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Результат прогона смены для сервиса (спец. simulation, 5 и 7)
/// </summary>
public sealed class SimulationRunResult
{
    public required SimulationMetricsDto Metrics { get; init; }
    public required List<SimulationTickDto> Trace { get; init; }
    public required int[][] Heatmap { get; init; }
    public required List<OrderSummaryDto> Orders { get; init; }
}

/// <summary>
/// Симуляция пикинга (спец. simulation, 4): тик — 0.5 секунды, пикер идёт по маршруту,
/// составленному по правилам температурной цепочки (сухое → охлаждение → заморозка),
/// уступая другим в узких проходах. Движение — одношаговый просмотр с приоритетом:
/// в один тик ходит тот, кто в этой смене меньше всего стоял в заторах; остальные
/// ждут или, запершись дольше порога, перестраиваются в объём через кросс-проход
/// </summary>
public sealed class PickerSimulation
{
    /// <summary>Длительность тика, секунды</summary>
    public const double TickSeconds = 0.5;

    /// <summary>Шаг сетки, метры</summary>
    public const double CellMeters = 0.6;

    /// <summary>Упаковка заказа на станции: 30 секунд</summary>
    private const int PackTicks = 60;

    /// <summary>
    /// Столько тиков подряд в заторе — и пикер быстро уступает: шагает в соседнюю
    /// свободную клетку перпендикулярно пути, пропуская встречного (как живой пикер
    /// в узком проходе). Раньше уступка случалась только через 40 тиков — пикеры
    /// простояли лоб в лоб до двух минут
    /// </summary>
    private const int YieldTicks = 6;

    /// <summary>
    /// Столько тиков затора — и пикер, которому некуда уступать, перестраивается в объём.
    /// Позже старого порога (6): частые перестроения с штрафом за «недавние клетки»
    /// тащили пикеров на длинные дуги через пустые зоны
    /// </summary>
    private const int RerouteStuckTicks = 16;

    /// <summary>Потолок смены: 6 часов симуляционного времени</summary>
    private const long MaxTicks = 43_200;

    private readonly TopologyDto _topology;
    private readonly IReadOnlyList<SimulationOrder> _orders;
    private readonly int _pickerCount;
    private readonly StoreGrid _grid;
    private readonly Dictionary<string, ShelfSlotDto> _skuSlots = new(StringComparer.Ordinal);
    private readonly CellDto[] _homes;
    private readonly int[,] _heatmap;
    private readonly List<PickerState> _pickers = [];
    private readonly Queue<SimulationOrder> _waiting = new();
    private readonly List<SimulationTickDto> _trace = [];
    private readonly List<OrderSummaryDto> _orderSummaries = [];
    private int _nextOrderIndex;

    /// <summary>Клетки матрицы расстояний: проходы слотов и станции упаковки</summary>
    private readonly List<CellDto> _distCells = [];

    /// <summary>Точные кратчайшие пути между проходами (BFS = путь A*)</summary>
    private int[,] _distances = new int[0, 0];

    public PickerSimulation(TopologyDto topology, IReadOnlyList<SimulationOrder> orders, int pickerCount)
    {
        _topology = topology;
        _orders = orders;
        _pickerCount = Math.Max(1, pickerCount);
        _grid = StoreGrid.From(topology);
        _heatmap = new int[topology.Width, topology.Height];

        foreach (var shelf in topology.Shelves)
        {
            foreach (var slot in shelf.Slots)
            {
                if (slot.SkuId != null) _skuSlots[slot.SkuId] = slot;
            }
        }

        _homes = BuildHomes();
        BuildDistanceMatrix();
    }

    /// <summary>
    /// Матрица расстояний: обход визитов жадный по ней, и она же — длина пути,
    /// который пройдёт A* (BFS на невзвешенной решётке = кратчайший путь).
    /// Манхэттен в зале с комнатами и колоннами занижал бы пробег на десятки процентов
    /// </summary>
    private void BuildDistanceMatrix()
    {
        foreach (var shelf in _topology.Shelves)
        {
            foreach (var slot in shelf.Slots)
            {
                if (GridDistances.IndexOf(_distCells, slot.Facing) < 0) _distCells.Add(slot.Facing);
            }
        }

        foreach (var packing in _topology.PackingCells)
        {
            if (GridDistances.IndexOf(_distCells, packing) < 0) _distCells.Add(packing);
        }

        _distances = GridDistances.Between(_grid, _distCells);
    }

    /// <summary>Прогнать смену до завершения всех заказов или потолка тиков</summary>
    public SimulationRunResult Run()
    {
        for (var i = 0; i < _pickerCount; i++)
        {
            _pickers.Add(new PickerState
            {
                Id = i,
                X = _homes[i].X,
                Y = _homes[i].Y,
                Home = _homes[i]
            });
        }

        var tick = 0L;
        while (tick < MaxTicks)
        {
            ReleaseArrivedOrders(tick);

            var allDone = _nextOrderIndex >= _orders.Count && _waiting.Count == 0
                          && _pickers.All(p => p.Order == null && p.Activity != PickerActivity.Packing);
            if (allDone) break;

            StepTick(tick);
            RecordFrame(tick);
            tick++;
        }

        return BuildResult(tick);
    }

    // ── Ход смены ──

    private void ReleaseArrivedOrders(long tick)
    {
        while (_nextOrderIndex < _orders.Count && _orders[_nextOrderIndex].ArriveAtTick <= tick)
        {
            _waiting.Enqueue(_orders[_nextOrderIndex]);
            _nextOrderIndex++;
        }
    }

    /// <summary>
    /// Один тик: приоритет — кто меньше стоял в заторах за смену (спец. simulation, 4.2).
    /// Ходы фиксируются в таблицах клармов и обменов, чтобы встречные в одноколейном
    /// проходе не «протелепортировались» друг сквозь друга
    /// </summary>
    private void StepTick(long tick)
    {
        var claimed = new Dictionary<int, int>();
        var moves = new List<(int FromX, int FromY, int ToX, int ToY)>();

        foreach (var picker in _pickers.OrderBy(p => p.CongestionTicks).ThenBy(p => p.Id))
        {
            StepPicker(picker, tick, claimed, moves);
        }
    }

    private void StepPicker(PickerState picker, long tick, Dictionary<int, int> claimed,
        List<(int FromX, int FromY, int ToX, int ToY)> moves)
    {
        switch (picker.Activity)
        {
            case PickerActivity.Idle:
                TryTakeOrder(picker, tick);
                return;

            case PickerActivity.Picking:
                if (--picker.Timer <= 0) FinishVisit(picker);
                return;

            case PickerActivity.Packing:
                if (--picker.Timer <= 0) FinishOrder(picker, tick);
                return;

            case PickerActivity.Walking:
                Walk(picker, tick, claimed, moves);
                return;
        }
    }

    private void TryTakeOrder(PickerState picker, long tick)
    {
        while (_waiting.Count > 0)
        {
            var order = _waiting.Dequeue();
            var trips = BuildTrips(order, picker.Home);
            if (trips.Count == 0) continue; // все SKU заказа не выложены — заказ пропускаем

            picker.Order = order;
            picker.OrderStartedAtTick = tick;
            picker.OrderDistanceStart = picker.DistanceCells;
            picker.Trips = trips;
            picker.TripIndex = 0;
            picker.VisitIndex = 0;
            picker.TripCount += trips.Count;
            StartTrip(picker);
            return;
        }
    }

    /// <summary>Шаг по маршруту: цель — следующая клетка; занята, занята klармом или обмен — ожидание</summary>
    private void Walk(PickerState picker, long tick, Dictionary<int, int> claimed,
        List<(int FromX, int FromY, int ToX, int ToY)> moves)
    {
        var targetIndex = picker.RouteIndex + 1;
        if (targetIndex >= picker.Route.Count)
        {
            ArriveAtSegmentGoal(picker);
            return;
        }

        var target = picker.Route[targetIndex];
        var cellIndex = _grid.Index(target.X, target.Y);
        var blocked = claimed.ContainsKey(cellIndex)
                      || OccupiedByOther(picker, target.X, target.Y)
                      || SwappedWith(picker, target.X, target.Y, moves);

        if (blocked)
        {
            picker.WaitStreak++;
            picker.CongestionTicks++;

            // Лобовым и в хвост не стоять: застой больше порога — быстро уступи в
            // свободную клетку перпендикулярно пути, пропуская встречного, и перестройся
            if (picker.WaitStreak >= YieldTicks && StepAside(picker, claimed, moves))
            {
                Reroute(picker);
                return;
            }

            // Уступать некуда и пикер всё ещё стоит — перестройся в объём, но не
            // слишком часто: дуги через пустые зоны дороже короткого ожидания
            if (picker.WaitStreak > RerouteStuckTicks && picker.WaitStreak % 8 == 0) Reroute(picker);
            return;
        }

        claimed[cellIndex] = picker.Id;
        moves.Add((picker.X, picker.Y, target.X, target.Y));

        picker.X = target.X;
        picker.Y = target.Y;
        picker.RouteIndex = targetIndex;
        picker.WaitStreak = 0;
        picker.DistanceCells++;
        _heatmap[target.X, target.Y]++;

        picker.RecentCells.Enqueue(cellIndex);
        while (picker.RecentCells.Count > 4) picker.RecentCells.Dequeue();

        if (targetIndex == picker.Route.Count - 1) ArriveAtSegmentGoal(picker);
    }

    /// <summary>Конец сегмента: визит — выбор SKU, дом — выгрузка тележки или упаковка</summary>
    private void ArriveAtSegmentGoal(PickerState picker)
    {
        if (picker.SegmentVisit is { } visit)
        {
            picker.Activity = PickerActivity.Picking;
            picker.Timer = visit.PickTicks;
            return;
        }

        // дом: выгрузили тележку — берём следующую или упаковываем
        picker.TripIndex++;
        picker.VisitIndex = 0;
        if (picker.TripIndex < picker.Trips.Count)
        {
            StartTrip(picker);
            return;
        }

        picker.Activity = PickerActivity.Packing;
        picker.Timer = PackTicks;
    }

    private void FinishVisit(PickerState picker)
    {
        picker.VisitIndex++;
        var trip = picker.Trips[picker.TripIndex];

        // следующий визит тележки — жадно к ближайшему незабранному
        while (picker.VisitIndex < trip.Count)
        {
            var next = trip[picker.VisitIndex];
            var leg = PathFinder.Find(_grid, new CellDto { X = picker.X, Y = picker.Y }, next.Facing);
            picker.VisitIndex++;
            if (leg == null) continue; // недостижимый слот — пропуск

            picker.Route = leg;
            picker.RouteIndex = 0;
            picker.SegmentVisit = next;
            picker.Activity = PickerActivity.Walking;
            return;
        }

        // тележка собрана — домой выгружать
        var homeLeg = PathFinder.Find(_grid, new CellDto { X = picker.X, Y = picker.Y }, picker.Home);
        if (homeLeg == null)
        {
            picker.Activity = PickerActivity.Packing;
            picker.Timer = PackTicks;
            return;
        }

        picker.Route = homeLeg;
        picker.RouteIndex = 0;
        picker.SegmentVisit = null;
        picker.Activity = PickerActivity.Walking;
    }

    private void FinishOrder(PickerState picker, long tick)
    {
        if (picker.Order != null)
        {
            _orderSummaries.Add(new OrderSummaryDto
            {
                Number = picker.Order.Number,
                SkuIds = [.. picker.Order.SkuIds],
                PickTimeSeconds = (tick - picker.OrderStartedAtTick) * TickSeconds,
                DistanceMeters = (picker.DistanceCells - picker.OrderDistanceStart) * CellMeters,
                Route = BuildRoute(picker.Trips)
            });
            picker.CompletedOrders++;
            picker.PickTimeSumSeconds += (tick - picker.OrderStartedAtTick) * TickSeconds;
        }

        picker.Order = null;
        picker.Trips = [];
        picker.TripIndex = 0;
        picker.VisitIndex = 0;
        picker.Route = [];
        picker.RouteIndex = 0;
        picker.SegmentVisit = null;
        picker.Activity = PickerActivity.Idle;
    }

    /// <summary>
    /// Маршрут обхода заказа: тележки подряд, внутри тележки — слоты в порядке обхода
    /// (спец. product.md, 4.3). Это то, что пикер получает как задание: куда идти и
    /// что брать, шаг за шагом
    /// </summary>
    private static OrderRouteDto BuildRoute(List<List<Visit>> trips)
    {
        var route = new OrderRouteDto();
        foreach (var trip in trips)
        {
            foreach (var visit in trip)
            {
                route.Steps.Add(new OrderRouteStepDto
                {
                    SkuId = visit.SkuId,
                    Facing = new CellDto { X = visit.Facing.X, Y = visit.Facing.Y }
                });
            }
        }

        return route;
    }

    // ── Маршруты ──

    /// <summary>Маршрут текущей тележки от текущей клетки пикера до первого забора</summary>
    private void StartTrip(PickerState picker)
    {
        var trip = picker.Trips[picker.TripIndex];
        while (picker.VisitIndex < trip.Count)
        {
            var next = trip[picker.VisitIndex];
            var leg = PathFinder.Find(_grid, new CellDto { X = picker.X, Y = picker.Y }, next.Facing);
            if (leg != null)
            {
                picker.Route = leg;
                picker.RouteIndex = 0;
                picker.SegmentVisit = next;
                picker.Activity = PickerActivity.Walking;
                return;
            }

            picker.VisitIndex++; // недостижимый слот — пропуск
        }

        // все слоты тележки недостижимы — домой выгружать
        var homeLeg = PathFinder.Find(_grid, new CellDto { X = picker.X, Y = picker.Y }, picker.Home);
        if (homeLeg == null)
        {
            picker.Activity = PickerActivity.Packing;
            picker.Timer = PackTicks;
            return;
        }

        picker.Route = homeLeg;
        picker.RouteIndex = 0;
        picker.SegmentVisit = null;
        picker.Activity = PickerActivity.Walking;
    }

    /// <summary>
    /// Тележки заказа: раскладка по вместимости, внутри тележки — порядок зон
    /// температурной цепочки (сухое → охлаждение → заморозка) и жадный ближайший
    /// сосед внутри зоны (спец. simulation, 4.1 и 4.4)
    /// </summary>
    private List<List<Visit>> BuildTrips(SimulationOrder order, CellDto chainStart)
    {
        var visits = new List<Visit>();
        foreach (var skuId in order.SkuIds)
        {
            if (!_skuSlots.TryGetValue(skuId, out var slot)) continue; // SKU не выложен — пропуск
            var sku = SkuCatalog.ById[skuId];
            visits.Add(new Visit(skuId, slot.Facing, sku.PickTicks, sku.Zone, sku.WeightKg, sku.VolumeLiters));
        }

        var byZone = visits.GroupBy(v => v.Zone).OrderBy(g => g.Key).SelectMany(g => g).ToList();

        var trips = new List<List<Visit>>();
        var current = new List<Visit>();
        var kg = 0.0;
        var liters = 0.0;

        foreach (var visit in byZone)
        {
            if (current.Count > 0 &&
                (kg + visit.WeightKg > SkuCatalog.CartCapacityKg ||
                 liters + visit.VolumeLiters > SkuCatalog.CartCapacityLiters))
            {
                trips.Add(OrderWithinTrip(current, chainStart));
                current = [];
                kg = 0;
                liters = 0;
            }

            current.Add(visit);
            kg += visit.WeightKg;
            liters += visit.VolumeLiters;
        }

        if (current.Count > 0) trips.Add(OrderWithinTrip(current, chainStart));
        return trips;
    }

    /// <summary>
    /// Жадный ближайший сосед внутри каждой зоны; зоны — в порядке цепочки.
    /// Расстояния — точные (матрица BFS), а не манхэттен: в зале с комнатами,
    /// колоннами и дверями манхэттен занижает пробег там, где путь идёт в обход
    /// </summary>
    private List<Visit> OrderWithinTrip(List<Visit> visits, CellDto chainStart)
    {
        var ordered = new List<Visit>(visits.Count);
        var currentIdx = GridDistances.IndexOf(_distCells, chainStart);

        foreach (var zoneGroup in visits.GroupBy(v => v.Zone).OrderBy(g => g.Key))
        {
            var remaining = zoneGroup
                .Select(v => (Visit: v, Idx: GridDistances.IndexOf(_distCells, v.Facing)))
                .ToList();

            while (remaining.Count > 0)
            {
                var best = 0;
                var bestDist = int.MaxValue;
                for (var i = 1; i < remaining.Count; i++)
                {
                    var d = currentIdx >= 0 && remaining[i].Idx >= 0
                        ? _distances[currentIdx, remaining[i].Idx]
                        : GridDistances.Unreachable;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = i;
                    }
                }

                var (visit, idx) = remaining[best];
                remaining.RemoveAt(best);
                ordered.Add(visit);
                currentIdx = idx;
            }
        }

        return ordered;
    }

    /// <summary>
    /// Перестроение застрявшего: A* с штрафом за клетки других пикеров — маршрут
    /// уходит через соседний кросс-проход (спец. simulation, 4.2)
    /// </summary>
    private void Reroute(PickerState picker)
    {
        picker.RerouteCount++;

        var blocked = new HashSet<int>();
        foreach (var other in _pickers)
        {
            if (other.Id != picker.Id) blocked.Add(_grid.Index(other.X, other.Y));
        }

        var from = new CellDto { X = picker.X, Y = picker.Y };
        var goal = picker.SegmentVisit is { } visit ? visit.Facing : picker.Home;

        // клетки, которые пикер прошёл последними: штраф за них не даёт перестроенному
        // сразу же развернуться вспять и качаться туда-обратно
        var leg = PathFinder.Find(_grid, from, goal, cell =>
        {
            var index = _grid.Index(cell.X, cell.Y);
            if (blocked.Contains(index)) return 50;
            return picker.RecentCells.Contains(index) ? 10 : 0;
        });
        // объём не найден — лучше общий путь, чем стоять: пикер дойдёт и подождёт у самой клетки
        leg ??= PathFinder.Find(_grid, from, goal);
        if (leg == null) return;

        picker.Route = leg;
        picker.RouteIndex = 0;
    }

    /// <summary>
    /// Быстрая уступка: пикер, застрявший в узком проходе, шагает в соседнюю свободную
    /// клетку — прежде всего перпендикулярно своему направлению (в двухклеточном
    /// проходе встречный проходит по освобождённому ряду). Из равных выбирается клетка
    /// с бо́льшим числом свободных соседей (мобильность): в тупик с одним выходом
    /// уступаться нельзя — там пикер застрянет намертво. Занятые и заклеймленные в этом
    ///тике клетки исключаются. false — уступаться некуда, пикер подождёт и перестроится
    /// </summary>
    private bool StepAside(PickerState picker, Dictionary<int, int> claimed,
        List<(int FromX, int FromY, int ToX, int ToY)> moves)
    {
        // направление пути: текущая клетка → следующая по маршруту
        var dirX = 0;
        var dirY = 0;
        if (picker.RouteIndex + 1 < picker.Route.Count)
        {
            var next = picker.Route[picker.RouteIndex + 1];
            dirX = Math.Sign(next.X - picker.X);
            dirY = Math.Sign(next.Y - picker.Y);
        }

        (int Dx, int Dy)[] offsets = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        var candidates = new List<(int X, int Y, int Perp, int Mobility)>();

        foreach (var (dx, dy) in offsets)
        {
            var x = picker.X + dx;
            var y = picker.Y + dy;
            if (!_grid.Walkable(x, y)) continue;

            var index = _grid.Index(x, y);
            if (OccupiedByOther(picker, x, y) || claimed.ContainsKey(index)) continue;

            // перпендикулярно пути (скалярное произведение нулевое) — уступить аллею
            var perp = dx * dirX + dy * dirY == 0 ? 1 : 0;

            // мобильность: свободные соседи без клетки-откуда — ноль означает тупик
            var mobility = 0;
            foreach (var (nx, ny) in offsets)
            {
                var cx = x + nx;
                var cy = y + ny;
                if (cx == picker.X && cy == picker.Y) continue;
                if (_grid.Walkable(cx, cy) && !OccupiedByOther(picker, cx, cy)) mobility++;
            }

            candidates.Add((x, y, perp, mobility));
        }

        if (candidates.Count == 0) return false;

        var best = candidates
            .OrderByDescending(c => c.Perp)
            .ThenByDescending(c => c.Mobility)
            .First();

        var bestIndex = _grid.Index(best.X, best.Y);
        claimed[bestIndex] = picker.Id;
        moves.Add((picker.X, picker.Y, best.X, best.Y));

        picker.X = best.X;
        picker.Y = best.Y;
        picker.WaitStreak = 0;
        picker.DistanceCells++;
        _heatmap[best.X, best.Y]++;

        picker.RecentCells.Enqueue(bestIndex);
        while (picker.RecentCells.Count > 4) picker.RecentCells.Dequeue();

        return true;
    }

    // ── Вспомогательное ──

    private bool OccupiedByOther(PickerState picker, int x, int y) =>
        _pickers.Any(p => p.Id != picker.Id && p.X == x && p.Y == y);

    private static bool SwappedWith(PickerState picker, int x, int y,
        List<(int FromX, int FromY, int ToX, int ToY)> moves) =>
        moves.Any(m => m.FromX == x && m.FromY == y && m.ToX == picker.X && m.ToY == picker.Y);

    /// <summary>
    /// Домашние клетки упаковки: пикер закреплён за своей станцией (round-robin по id) —
    /// станции разнесены, и idle-пикер больше не запечатывает выходы соседей (старый
    /// «ring»-разлёт вокруг одной точки это чинил, станции чинят лучше). Если станций
    /// меньше, чем пикеров, излишек встаёт в соседнюю проходимую клетку той же станции
    /// </summary>
    private CellDto[] BuildHomes()
    {
        var stations = _topology.PackingCells;
        if (stations.Count == 0) return FallbackHomes();

        var homes = new CellDto[_pickerCount];
        var taken = new HashSet<int>();

        for (var i = 0; i < _pickerCount; i++)
        {
            var station = stations[i % stations.Count];
            var home = station;

            if (taken.Contains(_grid.Index(station.X, station.Y)))
            {
                home = FreeNeighbour(station, taken) ?? station;
            }

            taken.Add(_grid.Index(home.X, home.Y));
            homes[i] = home;
        }

        return homes;
    }

    /// <summary>Топология из конструктора без станций: дом у нижней проходимой стены</summary>
    private CellDto[] FallbackHomes()
    {
        for (var y = _topology.Height - 1; y >= 0; y--)
        {
            for (var x = 0; x < _topology.Width; x++)
            {
                if (_grid.Walkable(x, y))
                {
                    return Enumerable.Range(0, _pickerCount)
                        .Select(i => new CellDto { X = x + i, Y = y })
                        .Where(c => _grid.Walkable(c.X, c.Y))
                        .DefaultIfEmpty(new CellDto { X = x, Y = y })
                        .ToArray();
                }
            }
        }

        return Enumerable.Range(0, _pickerCount)
            .Select(_ => new CellDto { X = 0, Y = 0 })
            .ToArray();
    }

    private CellDto? FreeNeighbour(CellDto station, HashSet<int> taken)
    {
        (int Dx, int Dy)[] offsets = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        foreach (var (dx, dy) in offsets)
        {
            var x = station.X + dx;
            var y = station.Y + dy;
            if (_grid.Walkable(x, y) && !taken.Contains(_grid.Index(x, y)))
            {
                return new CellDto { X = x, Y = y };
            }
        }

        return null;
    }

    private void RecordFrame(long tick)
    {
        _trace.Add(new SimulationTickDto
        {
            Tick = tick,
            Pickers = _pickers
                .OrderBy(p => p.Id)
                .Select(p => new PickerFrameDto
                {
                    X = p.X,
                    Y = p.Y,
                    Activity = p.Activity
                })
                .ToList()
        });
    }

    private SimulationRunResult BuildResult(long ticks)
    {
        var completed = Math.Max(1, _pickers.Sum(p => p.CompletedOrders));
        var distanceCells = _pickers.Sum(p => p.DistanceCells);
        var congestion = _pickers.Sum(p => p.CongestionTicks);
        var hours = ticks * TickSeconds / 3600.0;
        var trips = _pickers.Sum(p => p.TripCount);

        var metrics = new SimulationMetricsDto
        {
            AverageDistanceMeters = distanceCells * CellMeters / completed,
            AveragePickTimeSeconds = _pickers.Sum(p => p.PickTimeSumSeconds) / completed,
            CongestionDelayPercent = ticks > 0 ? congestion * 100.0 / (ticks * _pickerCount) : 0,
            OrdersPerPickerHour = hours > 0 ? completed / hours / _pickerCount : 0,
            TripsPerOrder = trips / (double)completed,
            CompletedOrders = _pickers.Sum(p => p.CompletedOrders),
            TotalTicks = ticks
        };

        var heatmap = new int[_topology.Width][];
        for (var x = 0; x < _topology.Width; x++)
        {
            heatmap[x] = new int[_topology.Height];
            for (var y = 0; y < _topology.Height; y++)
            {
                heatmap[x][y] = _heatmap[x, y];
            }
        }

        return new SimulationRunResult
        {
            Metrics = metrics,
            Trace = _trace,
            Heatmap = heatmap,
            Orders = _orderSummaries
        };
    }

    private readonly record struct Visit(string SkuId, CellDto Facing, int PickTicks, int Zone, double WeightKg, double VolumeLiters);

    private sealed class PickerState
    {
        public required int Id { get; init; }
        public required CellDto Home { get; init; }
        public int X { get; set; }
        public int Y { get; set; }
        public PickerActivity Activity { get; set; } = PickerActivity.Idle;
        public List<CellDto> Route { get; set; } = [];
        public int RouteIndex { get; set; }
        public Visit? SegmentVisit { get; set; }
        public SimulationOrder? Order { get; set; }
        public List<List<Visit>> Trips { get; set; } = [];
        public int TripIndex { get; set; }
        public int VisitIndex { get; set; }
        public int Timer { get; set; }
        public int WaitStreak { get; set; }
        public long CongestionTicks { get; set; }
        public double DistanceCells { get; set; }
        public double OrderDistanceStart { get; set; }
        public double PickTimeSumSeconds { get; set; }
        public long OrderStartedAtTick { get; set; }
        public int CompletedOrders { get; set; }
        public int TripCount { get; set; }
        public int RerouteCount { get; set; }

        /// <summary>Последние занятые клетки — для штрафа разворота при перестроении</summary>
        public Queue<int> RecentCells { get; } = new();
    }
}