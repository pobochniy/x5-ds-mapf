using X5DsMapf.Shared.Dto.Simulation;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Генератор топологии даркстора (спец. simulation, 2.3–2.5): реальное помещение —
/// irregular-контур (вырезы под подсобки), несущие колонны, морозильная камера и
/// холодильная комната со стенами и дверью, док приёмки, зона упаковки со станциями
/// и буфером выдачи под курьеров, разноразмерные стеллажи и промо-паллеты в проходе.
/// Планировки — по материалам из specs/simulation.md, раздел 2.4
/// </summary>
public static class TopologyGenerator
{
    public const string ExpressId = "express";
    public const string HubId = "hub";

    public static IReadOnlyList<SimulationPresetDto> Presets() =>
    [
        new()
        {
            Id = ExpressId,
            Name = "Экспресс-даркстор «Пятёрочка»",
            Description = "~500 м² в городском помещении бывшей торговли: irregular-контур, " +
                          "несущие колонны, морозильная камера с дверью, узкие проходы 1.2–1.8 м, " +
                          "станция упаковки и буфер выдачи. Заказы экспресс — 5–12 позиций",
            Width = 46,
            Height = 32
        },
        new()
        {
            Id = HubId,
            Name = "Крупный хаб «Впрок»",
            Description = "~3400 м²: холодильная и морозильная комнаты, док приёмки, " +
                          "магистраль 3 м и кросс-проходы, дальние ярусы под редкий спрос. " +
                          "Заказы «впрок» — до 45 позиций и 27 кг, тележка с боксами",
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

    // ── Экспресс 46×32 ≈ 500 м² ──

    private static TopologyDto BuildExpress()
    {
        var b = new Builder(46, 32);

        // Вырез под подсобку — Г-образный контур помещения
        b.FillWall(37, 0, 45, 7);

        // Северная зона: морозильные витрины у стены (в малом дарксторе отдельной
        // камеры нет — заморозка это лари вдоль стены) и холодильные горки
        b.Shelf(2, 2, 10, 2, zone: 2, levels: 2);
        b.Shelf(14, 2, 10, 2, zone: 2, levels: 2);
        b.Shelf(26, 2, 8, 2, zone: 1, levels: 1);
        b.Shelf(2, 7, 10, 2, zone: 1, levels: 1);
        b.Shelf(14, 7, 10, 2, zone: 1, levels: 1);
        b.Shelf(26, 7, 8, 2, zone: 1, levels: 1);

        // Бакалейные ряды: три линии горок 8×2, кросс-проходы x=10..11, 20..21, 30..31.
        // Ряд C стоит вплотную к магистрали: одномерный проход между рядом и магистралью
        // — ловушка, где два пикера не могут разойтись и качаются до конца смены
        foreach (var y in new[] { 11, 16, 22 })
        {
            foreach (var x in new[] { 2, 12, 22, 32 })
            {
                b.Shelf(x, y, 8, 2, zone: 0, levels: 3);
            }
        }

        // Колонны: в магистрали и в северном проходе
        b.Column(10, 20);
        b.Column(20, 20);
        b.Column(30, 20);
        b.Column(12, 10);
        b.Column(24, 10);

        // Промо-паллеты в проходе под бакалеей — сужают проход, затор
        b.Shelf(13, 25, 2, 2, zone: 0, levels: 1);
        b.Shelf(25, 25, 2, 2, zone: 0, levels: 1);

        // Зона упаковки: четыре станции у юго-запада
        b.PackingStation(4, 29);
        b.PackingStation(6, 29);
        b.PackingStation(8, 29);
        b.PackingStation(10, 29);

        // Буфер выдачи под курьеров у южной двери
        b.BufferRect(18, 28, 26, 30);
        b.Door(21, 31);
        b.Door(22, 31);

        // Док приёмки: западная стена
        b.Door(0, 14);
        b.Door(0, 15);

        return b.Build();
    }

    // ── Хаб 116×82 ≈ 3400 м² ──

    private static TopologyDto BuildHub()
    {
        var b = new Builder(116, 82);

        // Вырезы под подсобки и инженерные помещения
        b.FillWall(0, 0, 6, 5);
        b.FillWall(104, 72, 115, 81);

        // Морозильная камера (северо-восток): стена, дверь, три ряда морозильных стеллажей
        b.WallRing(86, 1, 110, 18, doors: [(96, 18), (97, 18), (98, 18), (99, 18)]);
        b.Shelf(88, 3, 10, 2, zone: 2, levels: 2);
        b.Shelf(88, 8, 10, 2, zone: 2, levels: 2);
        b.Shelf(88, 13, 10, 2, zone: 2, levels: 2);

        // Холодильная комната (север): стена, дверь, три ряда холодильных горок.
        // Ширина 12 (не 10) — в каталоге 35 охлаждённых SKU, а три ряда по 10 слотов
        // (30) их не вмещали: лишние не ставились и молча пропадали из заказов
        b.WallRing(62, 1, 84, 18, doors: [(71, 18), (72, 18), (73, 18), (74, 18)]);
        b.Shelf(64, 3, 12, 2, zone: 1, levels: 1);
        b.Shelf(64, 8, 12, 2, zone: 1, levels: 1);
        b.Shelf(64, 13, 12, 2, zone: 1, levels: 1);

        // Бакалейные ряды: шесть линий горок 10×2, шаг колонн 14
        foreach (var y in new[] { 20, 26, 32, 46, 52, 58 })
        {
            foreach (var x in new[] { 2, 16, 30, 44, 58, 72, 86, 100 })
            {
                b.Shelf(x, y, 10, 2, zone: 0, levels: 3);
            }
        }

        // Колонны: в магистрали и южном проходе
        foreach (var x in new[] { 22, 46, 70, 94 })
        {
            b.Column(x, 40);
        }

        foreach (var x in new[] { 26, 50, 74 })
        {
            b.Column(x, 62);
        }

        // Промо-паллеты в магистрали
        b.Shelf(50, 39, 2, 2, zone: 0, levels: 1);
        b.Shelf(80, 39, 2, 2, zone: 0, levels: 1);

        // Зона упаковки: шесть станций у юго-запада
        foreach (var x in new[] { 16, 20, 24, 28, 32, 36 })
        {
            b.PackingStation(x, 70);
        }

        // Буфер выдачи под курьеров у южной двери
        b.BufferRect(56, 66, 76, 72);
        b.Door(64, 81);
        b.Door(65, 81);
        b.Door(66, 81);

        // Док приёмки: северная стена; полоса под доками свободна
        b.Door(30, 0);
        b.Door(31, 0);
        b.Door(32, 0);

        return b.Build();
    }

    /// <summary>Сборщик стеллажей и стен — один на пресет, чтобы координаты читались списком</summary>
    private sealed class Builder(int width, int height)
    {
        public TopologyDto Topology { get; } = new() { Width = width, Height = height };

        private readonly HashSet<(int X, int Y)> _walls = [];
        private int _shelfId = 1;

        public Builder Column(int x, int y) => Wall(x, y);

        public Builder Wall(int x, int y)
        {
            if (x >= 0 && y >= 0 && x < width && y < height) _walls.Add((x, y));
            return this;
        }

        /// <summary>Заполненный стеной прямоугольник — вырез помещения или подсобка</summary>
        public Builder FillWall(int x1, int y1, int x2, int y2)
        {
            for (var y = y1; y <= y2; y++)
            {
                for (var x = x1; x <= x2; x++)
                {
                    Wall(x, y);
                }
            }

            return this;
        }

        /// <summary>Периметр комнаты; двери — щели в стене (проходимые клетки)</summary>
        public Builder WallRing(int x1, int y1, int x2, int y2, (int X, int Y)[]? doors = null)
        {
            var doorSet = new HashSet<(int, int)>(doors ?? []);
            for (var x = x1; x <= x2; x++)
            {
                if (!doorSet.Contains((x, y1))) Wall(x, y1);
                if (!doorSet.Contains((x, y2))) Wall(x, y2);
            }

            for (var y = y1; y <= y2; y++)
            {
                if (!doorSet.Contains((x1, y))) Wall(x1, y);
                if (!doorSet.Contains((x2, y))) Wall(x2, y);
            }

            return this;
        }

        /// <summary>Стеллаж со слотами на южной стороне — слоты смотрят в проход под стеллажом</summary>
        public Builder Shelf(int x, int y, int widthCells, int heightCells, int zone, int levels)
        {
            var shelf = new ShelfDto
            {
                Id = _shelfId++,
                X = x,
                Y = y,
                WidthCells = widthCells,
                HeightCells = heightCells,
                Zone = zone,
                Levels = levels,
                Slots = []
            };

            for (var i = 0; i < widthCells; i++)
            {
                shelf.Slots.Add(new ShelfSlotDto
                {
                    Facing = new CellDto { X = x + i, Y = y + heightCells }
                });
            }

            Topology.Shelves.Add(shelf);
            return this;
        }

        public Builder PackingStation(int x, int y)
        {
            Topology.PackingCells.Add(new CellDto { X = x, Y = y });
            return this;
        }

        public Builder BufferRect(int x1, int y1, int x2, int y2)
        {
            for (var y = y1; y <= y2; y++)
            {
                for (var x = x1; x <= x2; x++)
                {
                    Topology.BufferCells.Add(new CellDto { X = x, Y = y });
                }
            }

            return this;
        }

        public Builder Door(int x, int y)
        {
            Topology.Doors.Add(new CellDto { X = x, Y = y });
            return this;
        }

        public TopologyDto Build()
        {
            Topology.Blocks.AddRange(_walls.Select(w => new CellDto { X = w.X, Y = w.Y }));
            return Topology;
        }
    }

    /// <summary>
    /// Начальная («плохая») выкладка: SKU своей зоны раскладываются по ярусам зоны,
    /// хиты — в начало первого яруса (затор у популярных полок), тяжёлые упаковки —
    /// на полки, дальние от упаковки (пробег). Ре-слоттинг это разбирает
    /// </summary>
    public static TopologyDto AssignInitialStock(TopologyDto topology)
    {
        var packing = topology.PackingCells.Count > 0
            ? topology.PackingCells[0]
            : new CellDto { X = 0, Y = 0 };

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

            // тяжёлое — на дальние от упаковки полки, в полке с дальнего конца;
            // не влезло — переливается на соседнюю дальнюю полку (SKU не теряем)
            var farSlots = zoneShelves
                .OrderByDescending(s => Math.Abs(s.X - packing.X) + Math.Abs(s.Y - packing.Y))
                .SelectMany(s => s.Slots.OrderByDescending(slot => slot.Facing.X))
                .ToList();

            var heavyTaken = new HashSet<ShelfSlotDto>();
            for (var i = 0; i < heavy.Count && i < farSlots.Count; i++)
            {
                farSlots[i].SkuId = heavy[i].Id;
                heavyTaken.Add(farSlots[i]);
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

        return topology;
    }
}