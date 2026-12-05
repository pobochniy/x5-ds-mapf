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
        var orders = OrderGenerator.Generate(request.Orders, request.Seed, request.RushHourFactor);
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
        var orders = OrderGenerator.Generate(request.Orders, request.Seed, request.RushHourFactor);

        var before = new PickerSimulation(topology, orders, request.PickerCount).Run();

        var optimized = CloneTopology(topology);
        ReSlottingOptimizer.Optimize(optimized, orders);
        var after = new PickerSimulation(optimized, orders, request.PickerCount).Run();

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
    }

    /// <summary>
    /// Топология из конструктора: стеллажи в сетке, без наложений, слоты смотрят в
    /// проходимую клетку у своего стеллажа, упаковка достижима, SKU — из каталога
    /// </summary>
    private static void ValidateTopology(TopologyDto topology)
    {
        if (topology.Width is < 10 or > 300 || topology.Height is < 10 or > 300)
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }

        var grid = StoreGrid.From(topology);
        if (!grid.Walkable(topology.Packing.X, topology.Packing.Y))
        {
            throw new BadRequestException(SimulationMessages.InvalidTopology);
        }

        var occupied = new bool[topology.Width, topology.Height];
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
                    if (x < 0 || y < 0 || x >= topology.Width || y >= topology.Height || occupied[x, y])
                    {
                        throw new BadRequestException(SimulationMessages.InvalidTopology);
                    }

                    occupied[x, y] = true;
                }
            }

            foreach (var slot in shelf.Slots)
            {
                if (!grid.Walkable(slot.Facing.X, slot.Facing.Y) || occupied[slot.Facing.X, slot.Facing.Y])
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
        Packing = new CellDto { X = source.Packing.X, Y = source.Packing.Y },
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
    /// Тред прореживается до бюджета кадров: анимация клиента и так interpolирует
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