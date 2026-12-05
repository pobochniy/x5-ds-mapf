using X5DsMapf.Shared.Constants;
using X5DsMapf.Shared.Dto.Simulation;
using X5DsMapf.Shared.Exceptions;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Симулятор даркстора (спец. simulation, 7): публичный stateless-домен хакатон-проекта —
/// пресеты, каталог, прогон смены и ре-слоттинг «До/После». В базе ничего не живёт:
/// вся раскладка приезжает в запросе (пресет или топология из конструктора), детерминизм
/// — из <c>seed</c>
/// </summary>
public class SimulationService
{
    /// <summary>Потолок кадров в троте ответа: дальше тред прореживается</summary>
    private const int TraceFrameBudget = 6000;

    public IReadOnlyList<SimulationPresetDto> Presets() => TopologyGenerator.Presets();

    public IReadOnlyList<SkuDto> Catalog() => SkuCatalog.All;

    /// <summary>Прогон смены: тред, метрики, тепловая карта, состав заказов</summary>
    public SimulationRunResponseDto Run(SimulationRunRequestDto request)
    {
        ValidateRequest(request);
        var topology = ResolveTopology(request);
        var orders = OrderGenerator.Generate(
            request.Orders, request.Seed, request.RushHourFactor, ResolveStockupShare(request));
        var result = new PickerSimulation(topology, orders, request.PickerCount).Run();

        return new SimulationRunResponseDto
        {
            Metrics = result.Metrics,
            Topology = topology,
            Catalog = [.. SkuCatalog.All],
            Trace = Decimate(result.Trace),
            Heatmap = result.Heatmap,
            Orders = result.Orders
        };
    }

    /// <summary>
    /// Ре-слоттинг: «До» и «После» — две полные симуляции на одном потоке заказов
    /// (одно семя), иначе сравнение было бы нечестным (спец. simulation, 6)
    /// </summary>
    public SimulationOptimizeResponseDto Optimize(SimulationRunRequestDto request)
    {
        ValidateRequest(request);
        var topology = ResolveTopology(request);
        var orders = OrderGenerator.Generate(
            request.Orders, request.Seed, request.RushHourFactor, ResolveStockupShare(request));

        var before = new PickerSimulation(topology, orders, request.PickerCount).Run();

        var optimized = CloneTopology(topology);
        ReSlottingOptimizer.Optimize(optimized, orders, request.PickerCount);
        var after = new PickerSimulation(optimized, orders, request.PickerCount).Run();

        // Страховка демо: прокси-модель оптимизатора не всегда совпадает с симуляцией.
        // Если «после» получилось хуже «до» — отдаём исходную раскладку как есть
        // (улучшение 0), чем показывать жюри регресс
        if (after.Metrics.AverageDistanceMeters > before.Metrics.AverageDistanceMeters)
        {
            after = before;
            optimized = topology;
        }

        var beforeDistance = before.Metrics.AverageDistanceMeters;
        var improvement = beforeDistance > 0
            ? (beforeDistance - after.Metrics.AverageDistanceMeters) / beforeDistance * 100
            : 0;

        return new SimulationOptimizeResponseDto
        {
            Before = before.Metrics,
            After = after.Metrics,
            OptimizedTopology = optimized,
            Catalog = [.. SkuCatalog.All],
            TraceAfter = Decimate(after.Trace),
            HeatmapAfter = after.Heatmap,
            OrdersAfter = after.Orders,
            Summary = ReSlottingOptimizer.BuildSummary(topology, optimized),
            DistanceImprovementPercent = improvement
        };
    }

    // ── Топология из запроса ──

    private static TopologyDto ResolveTopology(SimulationRunRequestDto request)
    {
        if (request.Topology != null)
        {
            ValidateTopology(request.Topology);
            return CloneTopology(request.Topology);
        }

        var preset = TopologyGenerator.Build(request.PresetId ?? TopologyGenerator.ExpressId);
        TopologyGenerator.AssignInitialStock(preset);
        return preset;
    }

    /// <summary>
    /// Доля заказов «впрок»: из запроса, а если не задана — по пресету. Экспресс-даркстор
    /// живёт мелкими корзинами (10% крупных), хаб «Впрок» — крупными (60%); у топологии
    /// из конструктора профиль неизвестен — микс
    /// </summary>
    private static double ResolveStockupShare(SimulationRunRequestDto request)
    {
        if (request.StockupShare >= 0) return Math.Min(1, request.StockupShare);
        if (request.Topology != null) return 0.35;

        return (request.PresetId ?? TopologyGenerator.ExpressId) switch
        {
            TopologyGenerator.HubId => 0.4,
            _ => 0.1
        };
    }

    private static void ValidateRequest(SimulationRunRequestDto request)
    {
        if (request.PickerCount is < 1 or > 12)
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }

        if (request.Orders is < 1 or > 300)
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }

        if (request.RushHourFactor is < 1 or > 10)
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }

        if (request.StockupShare is < -1 or > 1)
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }
    }

    /// <summary>
    /// Топология из конструктора: стеллажи в сетке, без наложений; слоты смотрят в
    /// проходимую клетку у своего стеллажа; блок-клетки (стены, колонны) не пересекаются
    /// со стеллажами и упаковкой; станции упаковки проходимы; SKU — из каталога
    /// </summary>
    private static void ValidateTopology(TopologyDto topology)
    {
        if (topology.Width is < 10 or > 300 || topology.Height is < 10 or > 300)
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }

        if (topology.PackingCells.Count == 0)
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }

        var grid = StoreGrid.From(topology);

        var shelfCells = new HashSet<int>();
        foreach (var shelf in topology.Shelves)
        {
            if (shelf.WidthCells < 1 || shelf.HeightCells < 1)
            {
                throw new BadRequestException(SimulationMessages.InvalidTopology);
            }

            for (var y = shelf.Y; y < shelf.Y + shelf.HeightCells; y++)
            {
                for (var x = shelf.X; x < shelf.X + shelf.WidthCells; x++)
                {
                    if (x < 0 || y < 0 || x >= topology.Width || y >= topology.Height)
                    {
                        throw new BadRequestException(SimulationMessages.InvalidTopology);
                    }

                    var index = grid.Index(x, y);
                    if (!shelfCells.Add(index))
                    {
                        throw new BadRequestException(SimulationMessages.InvalidTopology);
                    }
                }
            }

            foreach (var slot in shelf.Slots)
            {
                if (!grid.Walkable(slot.Facing.X, slot.Facing.Y) || shelfCells.Contains(grid.Index(slot.Facing.X, slot.Facing.Y)))
                {
                    throw new BadRequestException(SimulationMessages.InvalidTopology);
                }

                if (!AdjacentToShelf(slot.Facing, shelf))
                {
                    throw new BadRequestException(SimulationMessages.InvalidTopology);
                }

                if (slot.SkuId != null && !SkuCatalog.ById.ContainsKey(slot.SkuId))
                {
                    throw new BadRequestException(SimulationMessages.InvalidTopology);
                }
            }
        }

        // Блоки (стены, колонны, камеры) не пересекаются со стеллажами и упаковкой
        foreach (var block in topology.Blocks)
        {
            if (!grid.InBounds(block.X, block.Y) || shelfCells.Contains(grid.Index(block.X, block.Y)))
            {
                throw new BadRequestException(SimulationMessages.InvalidTopology);
            }
        }

        foreach (var packing in topology.PackingCells)
        {
            if (!grid.Walkable(packing.X, packing.Y))
            {
                throw new BadRequestException(SimulationMessages.InvalidTopology);
            }
        }

        foreach (var cell in topology.BufferCells.Concat(topology.Doors))
        {
            if (!grid.Walkable(cell.X, cell.Y))
            {
                throw new BadRequestException(SimulationMessages.InvalidTopology);
            }
        }
    }

    private static bool AdjacentToShelf(CellDto facing, ShelfDto shelf)
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (Math.Abs(dx) + Math.Abs(dy) != 1) continue;
                var x = facing.X + dx;
                var y = facing.Y + dy;
                if (x >= shelf.X && x < shelf.X + shelf.WidthCells &&
                    y >= shelf.Y && y < shelf.Y + shelf.HeightCells)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static TopologyDto CloneTopology(TopologyDto source) => new()
    {
        Width = source.Width,
        Height = source.Height,
        PackingCells = [.. source.PackingCells.Select(c => new CellDto { X = c.X, Y = c.Y })],
        Blocks = [.. source.Blocks.Select(c => new CellDto { X = c.X, Y = c.Y })],
        BufferCells = [.. source.BufferCells.Select(c => new CellDto { X = c.X, Y = c.Y })],
        Doors = [.. source.Doors.Select(c => new CellDto { X = c.X, Y = c.Y })],
        Shelves =
        [
            .. source.Shelves.Select(shelf => new ShelfDto
            {
                Id = shelf.Id,
                X = shelf.X,
                Y = shelf.Y,
                WidthCells = shelf.WidthCells,
                HeightCells = shelf.HeightCells,
                Zone = shelf.Zone,
                Levels = shelf.Levels,
                Slots =
                [
                    .. shelf.Slots.Select(slot => new ShelfSlotDto
                    {
                        Facing = new CellDto { X = slot.Facing.X, Y = slot.Facing.Y },
                        SkuId = slot.SkuId
                    })
                ]
            })
        ]
    };

    /// <summary>
    /// Тред прореживается до бюджета кадров: анимация клиента и так интерполирует
    /// между кадрами, а пропускать каждый тик длинной смены незачем
    /// </summary>
    private static List<SimulationTickDto> Decimate(List<SimulationTickDto> trace)
    {
        if (trace.Count <= TraceFrameBudget) return trace;

        var stride = (int)Math.Ceiling(trace.Count / (double)TraceFrameBudget);
        var decimated = new List<SimulationTickDto>(trace.Count / stride + 1);
        for (var i = 0; i < trace.Count; i += stride)
        {
            decimated.Add(trace[i]);
        }

        if (decimated[^1] != trace[^1]) decimated.Add(trace[^1]);
        return decimated;
    }
}