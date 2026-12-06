namespace X5DsMapf.Shared.Dto.Simulation;

using X5DsMapf.Shared.Enums;

/// <summary>
/// Пресет топологии даркстора (спец. simulation, 2.3): готовая раскладка стеллажей,
/// из которой жюри или разработчик начинает смену
/// </summary>
public class SimulationPresetDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
}

/// <summary>Ячейка сетки: координаты в шагах по 0.6 м (спец. simulation, 2)</summary>
public class CellDto
{
    public int X { get; set; }
    public int Y { get; set; }
}

/// <summary>SKU каталога (спец. simulation, 3.1): популярность — Парето, вес и объём — для тележки</summary>
public class SkuDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    /// <summary>Температурная зона: 0 — сухая, 1 — охлаждение, 2 — морозилка</summary>
    public int Zone { get; set; }
    public double Popularity { get; set; }
    public double WeightKg { get; set; }
    public double VolumeLiters { get; set; }

    /// <summary>Время выбора SKU у полки в тиках (спец. simulation, 4.5)</summary>
    public int PickTicks { get; set; }
}

/// <summary>Слот стеллажа: проходимая клетка прохода перед стеллажом и стоящий на нём SKU</summary>
public class ShelfSlotDto
{
    public CellDto Facing { get; set; } = new();
    /// <summary>Id SKU из каталога; null — слот пуст</summary>
    public string? SkuId { get; set; }
}

/// <summary>Стеллаж: прямоугольник ячеек одной зоны со слотами на стороне прохода</summary>
public class ShelfDto
{
    public int Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int WidthCells { get; set; }
    public int HeightCells { get; set; }
    /// <summary>Температурная зона: 0 — сухая, 1 — охлаждение, 2 — морозилка</summary>
    public int Zone { get; set; }

    /// <summary>
    /// Ярусов стеллажа — для объёмной отрисовки: лёгкие холодильные горки ниже,
    /// бакалейные торцы выше (источники — specs/simulation.md, 2.4)
    /// </summary>
    public int Levels { get; set; } = 2;

    public List<ShelfSlotDto> Slots { get; set; } = [];
}

/// <summary>
/// Топология даркстора (спец. simulation, 2): реальное помещение, а не квадрат —
/// стены и колонны непроходимы, морозильная камера — комната со стеной и дверью,
/// упаковка — станция, буфер — зона выдачи под курьеров
/// </summary>
public class TopologyDto
{
    public int Width { get; set; }
    public int Height { get; set; }

    /// <summary>
    /// Зоны упаковки/консолидации: отсюда старт пикеров и сюда возврат.
    /// Станций несколько — пикер закреплён за своей (round-robin по id)
    /// </summary>
    public List<CellDto> PackingCells { get; set; } = [];

    /// <summary>
    /// Непроходимые клетки внутри ограничивающего прямоугольника: стены irregular-помещения,
    /// несущие колонны, стены морозильной камеры. Двери — щели в стенах (проходимые клетки)
    /// </summary>
    public List<CellDto> Blocks { get; set; } = [];

    /// <summary>Зона выдачи под курьеров — проходимая, рядом с дверью; визуальный ориентир</summary>
    public List<CellDto> BufferCells { get; set; } = [];

    /// <summary>Двери помещения (щели в стенах) — визуальные маркеры, проходимые клетки</summary>
    public List<CellDto> Doors { get; set; } = [];

    public List<ShelfDto> Shelves { get; set; } = [];
}

/// <summary>
/// Запрос на прогон смены (спец. simulation, 7): пресет или топология из конструктора,
/// число пикеров и заказов, семя — детерминизм потока заказов
/// </summary>
public class SimulationRunRequestDto
{
    /// <summary>Id пресета: <c>express-350</c> или <c>hub-3500</c></summary>
    public string? PresetId { get; set; }

    /// <summary>Топология из конструктора — перекрывает пресет</summary>
    public TopologyDto? Topology { get; set; }

    public int PickerCount { get; set; } = 4;
    public int Orders { get; set; } = 40;
    public int Seed { get; set; } = 42;

    /// <summary>Всплеск заказов («час пик»): во сколько раз плотность потока выше базовой</summary>
    public double RushHourFactor { get; set; } = 1.0;

    /// <summary>
    /// Доля крупных заказов «впрок» в потоке, 0..1. <c>-1</c> — берётся по пресету
    /// (экспресс — мелкие корзины, хаб — преимущественно «впрок»)
    /// </summary>
    public double StockupShare { get; set; } = -1;
}

/// <summary>Пикер на одном тике смены (спец. simulation, 7)</summary>
public class PickerFrameDto
{
    public int X { get; set; }
    public int Y { get; set; }
    public PickerActivity Activity { get; set; }
}

/// <summary>Тик смены: позиции всех пикеров (спец. simulation, 7)</summary>
public class SimulationTickDto
{
    public long Tick { get; set; }
    public List<PickerFrameDto> Pickers { get; set; } = [];
}

/// <summary>Метрики смены и заказов (спец. simulation, 5)</summary>
public class SimulationMetricsDto
{
    /// <summary>Средний пробег на заказ, метры</summary>
    public double AverageDistanceMeters { get; set; }

    /// <summary>Среднее время сборки заказа, секунды</summary>
    public double AveragePickTimeSeconds { get; set; }

    /// <summary>Доля тиков пикеров, потраченных на ожидание в заторах, проценты</summary>
    public double CongestionDelayPercent { get; set; }

    /// <summary>Заказов в час на одного пикера</summary>
    public double OrdersPerPickerHour { get; set; }

    /// <summary>Среднее число поездок тележки на заказ (весогабаритное ограничение)</summary>
    public double TripsPerOrder { get; set; }

    public int CompletedOrders { get; set; }
    public long TotalTicks { get; set; }
}

/// <summary>Шаг маршрута сборки заказа: слот-проход, куда идёт пикер, и товар на нём</summary>
public class OrderRouteStepDto
{
    public string SkuId { get; set; } = string.Empty;
    public CellDto Facing { get; set; } = new();
}

/// <summary>
/// Маршрут сборки заказа — последовательность слотов обхода (спец. product.md, 4.3):
/// «новый маршрут пикеру» как применимый результат, а не абстрактный пробег
/// </summary>
public class OrderRouteDto
{
    public List<OrderRouteStepDto> Steps { get; set; } = [];
}

/// <summary>Завершённый заказ: состав, время, пробег и маршрут обхода (спец. simulation, 5)</summary>
public class OrderSummaryDto
{
    public int Number { get; set; }
    public List<string> SkuIds { get; set; } = [];
    /// <summary>Время от взятия заказа до упаковки, секунды</summary>
    public double PickTimeSeconds { get; set; }
    /// <summary>Пробег пикера на заказ, метры</summary>
    public double DistanceMeters { get; set; }

    /// <summary>Порядок обхода слотов на этот заказ (тележки подряд)</summary>
    public OrderRouteDto Route { get; set; } = new();
}

/// <summary>Результат прогона смены (спец. simulation, 7)</summary>
public class SimulationRunResponseDto
{
    public SimulationMetricsDto Metrics { get; set; } = new();

    /// <summary>Топология, на которой прошёл прогон (пресет или топология из запроса)</summary>
    public TopologyDto Topology { get; set; } = new();

    /// <summary>Каталог SKU, участвовавший в прогоне — для подписей на клиенте</summary>
    public List<SkuDto> Catalog { get; set; } = [];

    public List<SimulationTickDto> Trace { get; set; } = [];

    /// <summary>Тепловая карта: счётчик проходов по каждой клетке [x][y] (спец. simulation, 5)</summary>
    public int[][] Heatmap { get; set; } = [];

    public List<OrderSummaryDto> Orders { get; set; } = [];
}

/// <summary>Крупная перестановка товара: куда и на сколько метров уехал SKU</summary>
public class SkuMoveDto
{
    public string SkuId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Расстояние, на которое товар переехал (манхэттен слот→слот), метры</summary>
    public double DistanceMovedMeters { get; set; }
}

/// <summary>
/// Сводка «за счёт чего» оптимизация дала пробег (спец. product.md, 4.4): вклад
/// каждого правила в метрах, чтобы «−20%» было объяснением, а не голой цифрой.
/// Считается сервером — он знает ко-occurrence и саму оптимизацию
/// </summary>
public class OptimizationSummaryDto
{
    /// <summary>Сколько товаров переехали между слотами</summary>
    public int MovedSkus { get; set; }

    /// <summary>Среднее расстояние ходовых SKU от упаковки, метры: до и после</summary>
    public double HeroDistBefore { get; set; }
    public double HeroDistAfter { get; set; }

    /// <summary>Среднее расстояние тяжёлого SKU от упаковки, метры: до и после</summary>
    public double HeavyDistBefore { get; set; }
    public double HeavyDistAfter { get; set; }

    /// <summary>Сколько частых пар (ко-occurrence) легли в соседние слоты: до и после</summary>
    public int CoPairsAdjacentBefore { get; set; }
    public int CoPairsAdjacentAfter { get; set; }

    /// <summary>Самые крупные перестановки (для списка «что куда переехало»)</summary>
    public List<SkuMoveDto> TopMoves { get; set; } = [];
}

/// <summary>Результат ре-слоттинга: «До / После» на одном потоке заказов (спец. simulation, 6)</summary>
public class SimulationOptimizeResponseDto
{
    public SimulationMetricsDto Before { get; set; } = new();
    public SimulationMetricsDto After { get; set; } = new();

    /// <summary>Оптимизированная раскладка «стеллаж ↔ SKU»</summary>
    public TopologyDto OptimizedTopology { get; set; } = new();

    /// <summary>Каталог SKU</summary>
    public List<SkuDto> Catalog { get; set; } = [];

    /// <summary>Тред прогона «После» — тот же поток заказов, что и у «До»</summary>
    public List<SimulationTickDto> TraceAfter { get; set; } = [];

    /// <summary>Тепловая карта «После» [x][y]</summary>
    public int[][] HeatmapAfter { get; set; } = [];

    /// <summary>
    /// Заказы «После» с маршрутами обхода — на том же потоке, что и заказы «До»
    /// (которые клиент берёт из ответа Run): сравнение маршрутов пикера До/После
    /// </summary>
    public List<OrderSummaryDto> OrdersAfter { get; set; } = [];

    /// <summary>Сводка «за счёт чего» получен эффект — объяснение цифр для оператора</summary>
    public OptimizationSummaryDto Summary { get; set; } = new();

    /// <summary>Во сколько процентов сократился средний пробег (отрицательное — вырос)</summary>
    public double DistanceImprovementPercent { get; set; }
}

/// <summary>
/// Запрос ИИ-объяснения результата оптимизации: фронт присылает обратно те же числа,
/// что лежат в ответе Optimize (сводку и метрики «до/после»), — сервер не пересчитывает
/// смену, а лишь переводит её в живой абзац. Поэтому эндпоинт дёшев и stateless.
/// </summary>
public class ExplainRequestDto
{
    public SimulationMetricsDto Before { get; set; } = new();
    public SimulationMetricsDto After { get; set; } = new();
    public OptimizationSummaryDto Summary { get; set; } = new();
    public double DistanceImprovementPercent { get; set; }
}

/// <summary>ИИ-объяснение «До / После» — один абзац живым языком (LLM или честный шаблон)</summary>
public class ExplainResponseDto
{
    public string Explanation { get; set; } = string.Empty;
}