using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using X5DsMapf.Services.Simulation;
using X5DsMapf.Shared.Dto.Simulation;

namespace X5DsMapf.Api.Controllers;

/// <summary>
/// Симулятор даркстора (спец. simulation, 7): публичный демо-раздел хакатона —
/// без входа и без пространства, поэтому весь контроллер под <c>[AllowAnonymous]</c>.
/// Симуляция stateless: раскладка приезжает в запросе, семя даёт детерминизм
/// </summary>
[Route("api/[controller]/[action]")]
[AllowAnonymous]
public class SimulationController(SimulationService simulation, ExplanationService explanation) : ControllerBase
{
    /// <summary>Пресеты топологии: экспресс-даркстор у дома и крупный хаб</summary>
    [HttpGet]
    [Produces(typeof(IReadOnlyList<SimulationPresetDto>))]
    public IActionResult Presets() => Ok(simulation.Presets());

    /// <summary>Каталог SKU — для подписей стеллажей и заказов на клиенте</summary>
    [HttpGet]
    [Produces(typeof(IReadOnlyList<SkuDto>))]
    public IActionResult Catalog() => Ok(simulation.Catalog());

    /// <summary>Прогон смены: тред, метрики, тепловая карта (спец. simulation, 5)</summary>
    [HttpPost]
    [Produces(typeof(SimulationRunResponseDto))]
    public IActionResult Run([FromBody] SimulationRunRequestDto dto) => Ok(simulation.Run(dto));

    /// <summary>Ре-слоттинг планограммы: метрики «До/После» и тред «После» (спец. simulation, 6)</summary>
    [HttpPost]
    [Produces(typeof(SimulationOptimizeResponseDto))]
    public IActionResult Optimize([FromBody] SimulationRunRequestDto dto) => Ok(simulation.Optimize(dto));

    /// <summary>
    /// ИИ-объяснение результата «До / После» одним абзацем (фича витрины, product/hypotheses H8):
    /// LLM, если задан токен в локальном секрете, иначе честный шаблон из тех же чисел.
    /// </summary>
    [HttpPost]
    [Produces(typeof(ExplainResponseDto))]
    public async Task<IActionResult> Explain([FromBody] ExplainRequestDto dto, CancellationToken ct) =>
        Ok(new ExplainResponseDto { Explanation = await explanation.Generate(dto, ct) });
}