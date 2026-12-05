using X5DsMapf.Shared.Errors;

namespace X5DsMapf.Shared.Constants;

/// <summary>
/// Отказы симулятора даркстора (словарь <c>simulation</c>). Публичный демо-раздел
/// не заводит кодов переводимых отказов формы — здесь только отказы запроса
/// (спец. simulation, 7)
/// </summary>
public static class SimulationMessages
{
    /// <summary>Запрошен пресет, которого нет: <c>express-350</c> или <c>hub-3500</c></summary>
    public static readonly ErrorMessage UnknownPreset = new(
        "simulation.error.unknownPreset",
        "Неизвестный пресет топологии");

    /// <summary>Топология из конструктора не проходит проверку: стеллаж вне сетки,
    /// наложился на другой или на упаковку, слот смотрит в непроходимую клетку</summary>
    public static readonly ErrorMessage InvalidTopology = new(
        "simulation.error.invalidTopology",
        "Топология не прошла проверку");

    /// <summary>Симуляция не уложилась в бюджет тиков</summary>
    public static readonly ErrorMessage SimulationTooLong = new(
        "simulation.error.tooLong",
        "Симуляция не завершилась за отведённое время");
}