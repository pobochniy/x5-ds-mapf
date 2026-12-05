using X5DsMapf.Shared.Dto.Simulation;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Генератор топологии даркстора (спец. simulation, 2.3): стеллажи рядами по яруса,
/// каждый ярус — своя температурная зона, проходы между колоннами — кросс-проходы
/// для перестроения. Начальная выкладка «Плохая»: хиты каждой зоны скучены в начале
/// ряда, тяжёлое — в дальнем от упаковки конце — заторы и пробег получает честными,
/// их разбирает ре-слоттинг (спец. simulation, 6)
/// </summary>
public static class TopologyGenerator
{
    public const string ExpressId = "express-350";
    public const string HubId = "hub-3500";

    /// <summary>Высота стеллажа в ячейках: у экспресса — 2, у хаба — 3</summary>
    private const int ExpressShelfHeight = 2;
    private const int HubShelfHeight = 3;

    public static IReadOnlyList<SimulationPresetDto> Presets() =>
    [
        new()
        {
            Id = ExpressId,
            Name = "Экспресс-даркстор у дома",
            Description = "~360 м², узкие проходы 1.2–1.8 м, три температурные зоны, " +
                          "высокая плотность заказов. Две тележки в проходе не разъезжаются",
            Width = 38,
            Height = 26
        },
        new()
        {
            Id = HubId,
            Name = "Крупный хаб",
            Description = "~3400 м², длинные магистральные аллеи и кросс-проходы, " +
                          "тяжёлые напитки у старта маршрута, фреш и заморозка в конце потока",
            Width = 116,
            Height = 82
        }
    ];

    public static TopologyDto Build(string presetId)
    {
        return presetId switch
        {
            ExpressId => BuildExpress(),
            HubId => BuildHub(),
            _ => throw new Shared.Exceptions.BadRequestException(
                Shared.Constants.SimulationMessages.UnknownPreset)
        };
    }

    /// <summary>Экспресс 38×26: ярусы по 2 ячейки, проходы 3 ячейки, упаковка снизу слева</summary>
    private static TopologyDto BuildExpress()
    {
        var rows = new (int Zone, int Y)[]
        {
            (2, 1),   // морозилка — верхний ярус у дальней стены
            (1, 6),   // охлаждение
            (1, 11),
            (0, 16),  // сухая — ближе к упаковке
            (0, 21)
        };

        return Build(38, 26, rows, ExpressShelfHeight, columnWidth: 7, columnStep: 9,
            packing: new CellDto { X = 3, Y = 24 });
    }

    /// <summary>Хаб 116×82: ярусы по 3 ячейки, широкие аллеи 3 ячейки, магистраль 5 ячеек</summary>
    private static TopologyDto BuildHub()
    {
        var rows = new (int Zone, int Y)[]
        {
            (2, 1),    // морозилка — конец потока
            (1, 8),
            (1, 15),
            (0, 22),
            (0, 29),
            (0, 36),
            (0, 48),   // ниже магистрали (y=43..47) — тяжёлые напитки у старта
            (0, 55),
            (0, 62)
        };

        return Build(116, 82, rows, HubShelfHeight, columnWidth: 8, columnStep: 11,
            packing: new CellDto { X = 5, Y = 75 });
    }

    private static TopologyDto Build(
        int width, int height, (int Zone, int Y)[] rows, int shelfHeight,
        int columnWidth, int columnStep, CellDto packing)
    {
        var shelves = new List<ShelfDto>();
        var id = 1;

        foreach (var (zone, y) in rows)
        {
            // старт с x=2: левый служебный край — два прохода, встречные пикеры
            // в одноколейном краю встают намертво
            for (var x = 2; x + columnWidth < width - 1; x += columnStep)
            {
                var shelf = new ShelfDto
                {
                    Id = id++,
                    X = x,
                    Y = y,
                    WidthCells = columnWidth,
                    HeightCells = shelfHeight,
                    Zone = zone,
                    Slots = BuildSlots(x, y, columnWidth, shelfHeight)
                };
                shelves.Add(shelf);
            }
        }

        return new TopologyDto
        {
            Width = width,
            Height = height,
            Packing = packing,
            Shelves = shelves
        };
    }

    /// <summary>
    /// Слоты стеллажа — клетки прохода с южной стороны (стеллажи всех пресетов
    /// смотрят на проход под собой): по слоту на колонну стеллажа
    /// </summary>
    private static List<ShelfSlotDto> BuildSlots(int x, int y, int columnWidth, int shelfHeight)
    {
        var slots = new List<ShelfSlotDto>(columnWidth);
        for (var i = 0; i < columnWidth; i++)
        {
            slots.Add(new ShelfSlotDto
            {
                Facing = new CellDto { X = x + i, Y = y + shelfHeight }
            });
        }

        return slots;
    }

    /// <summary>
    /// Начальная («плохая») выкладка: SKU своей зоны раскладываются по ярусам зоны,
    /// хиты — в начало первого яруса (затор у популярных полок), тяжёлые упаковки —
    /// в дальний конец последнего яруса зоны (пробег). Ре-слоттинг это разбирает
    /// </summary>
    public static void AssignInitialStock(TopologyDto topology)
    {
        var byZone = SkuCatalog.All.GroupBy(x => x.Zone).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var (zone, zoneSkus) in byZone)
        {
            var zoneShelves = topology.Shelves
                .Where(x => x.Zone == zone)
                .OrderBy(x => x.Y)
                .ThenBy(x => x.X)
                .ToList();

            if (zoneShelves.Count == 0) continue;

            var heavy = zoneSkus.Where(x => x.WeightKg >= 1.5)
                .OrderByDescending(x => x.WeightKg).ToList();
            var light = zoneSkus.Except(heavy)
                .OrderByDescending(x => x.Popularity)
                .ThenBy(x => x.Id, StringComparer.Ordinal)
                .ToList();

            // тяжёлое — в дальний от упаковки конец последнего яруса зоны
            var heavyShelf = zoneShelves[^1];
            var heavySlots = heavyShelf.Slots
                .OrderByDescending(x => x.Facing.X)
                .ToList();
            var heavyTaken = new HashSet<ShelfSlotDto>();
            for (var i = 0; i < heavy.Count && i < heavySlots.Count; i++)
            {
                heavySlots[i].SkuId = heavy[i].Id;
                heavyTaken.Add(heavySlots[i]);
            }

            // лёгкие — в оставшиеся слоты по порядку ярусов: хиты первыми встают
            // в начало первого яруса и создают затор, который снимет оптимизатор
            var lightIndex = 0;
            foreach (var shelf in zoneShelves)
            {
                foreach (var slot in shelf.Slots)
                {
                    if (lightIndex >= light.Count) break;
                    if (heavyTaken.Contains(slot) || slot.SkuId != null) continue;
                    slot.SkuId = light[lightIndex++].Id;
                }

                if (lightIndex >= light.Count) break;
            }
        }
    }
}