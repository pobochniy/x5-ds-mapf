using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using X5DsMapf.Shared.Dto.Simulation;
using X5DsMapf.Shared.Options;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Живым языком объясняет результат оптимизации выкладки — фича витрины для жюри
/// (product/hypotheses.md, H8): после «До / После» один абзац о том, что переставили
/// и почему пробег упал. Источник — те же числа, что и в сводке, поэтому объяснение
/// всегда правдиво.
///
/// Два источника фразы: LLM (если задан <see cref="ExplanationOptions.ApiKey"/> — токен
/// из локального секрета, не в git) и честный шаблон из данных. Шаблон — фолбэк по
/// умолчанию и при любом сбое сети/таймаута: витрина не должна падать из-за нейросети.
/// </summary>
public class ExplanationService(
    HttpClient httpClient,
    IOptions<ExplanationOptions> options,
    ILogger<ExplanationService> logger)
{
    private const string SystemPrompt =
        "Ты — продуктовый аналитик даркстора. Объясни жюри хакатона результат оптимизации " +
        "выкладки товаров одним коротким абзацем на русском: что переставили и почему пробег " +
        "и заторы снизились. Конкретно, с числами из данных, без воды и без выдуманных фактов. " +
        "Не более 4–5 предложений.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// Дробный разделитель — запятая: абзац по-русски, «69,1» рядом с «0.5» смотрелось бы неаккуратно
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    private static string Fmt(double value, string format) => value.ToString(format, Ru);

    /// Русская плюрализация для «товар»: 141 → товар, 142 → товара, 145 → товаров
    private static string SkuPlural(int n)
    {
        var mod10 = n % 10;
        var mod100 = n % 100;
        if (mod10 == 1 && mod100 != 11) return "товар";
        if (mod10 is >= 2 and <= 4 && (mod100 < 12 || mod100 > 14)) return "товара";
        return "товаров";
    }

    /// <summary>Абзац-объяснение: LLM при заданном токене, иначе шаблон из тех же чисел</summary>
    public async Task<string> Generate(ExplainRequestDto request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var template = BuildTemplate(request);
        var opts = options.Value;

        if (string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            return template;
        }

        try
        {
            var text = await CompleteAsync(opts, request, template, ct);
            return string.IsNullOrWhiteSpace(text) ? template : text.Trim();
        }
        catch (Exception e)
        {
            // сеть/таймаут/невалидный ответ/отмена — демо продолжает на честном шаблоне
            logger.LogWarning(e, "LLM explanation failed; falling back to the template");
            return template;
        }
    }

    private async Task<string?> CompleteAsync(
        ExplanationOptions opts, ExplainRequestDto request, string fallback, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, opts.TimeoutSeconds)));

        using var message = new HttpRequestMessage(HttpMethod.Post, opts.Endpoint);
        message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", opts.ApiKey);
        message.Content = JsonContent.Create(new
        {
            model = opts.Model,
            temperature = 0.4,
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = UserPrompt(request, fallback) }
            }
        });

        var client = httpClient;
        using var response = await client.SendAsync(message, timeout.Token);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
        if (doc.RootElement.TryGetProperty("choices", out var choices)
            && choices.GetArrayLength() > 0
            && choices[0].TryGetProperty("message", out var messageBody)
            && messageBody.TryGetProperty("content", out var content)
            && content.ValueKind == JsonValueKind.String)
        {
            return content.GetString();
        }

        return null;
    }

    private static string UserPrompt(ExplainRequestDto request, string fallback) =>
        "Данные оптимизации (JSON):\n" + JsonSerializer.Serialize(new
        {
            request.Summary.MovedSkus,
            ПробегДоМ = Math.Round(request.Before.AverageDistanceMeters, 1),
            ПробегПослеМ = Math.Round(request.After.AverageDistanceMeters, 1),
            ЭкономияПроцентов = Math.Round(request.DistanceImprovementPercent, 1),
            ХодовыеДоМ = Math.Round(request.Summary.HeroDistBefore, 1),
            ХодовыеПослеМ = Math.Round(request.Summary.HeroDistAfter, 1),
            ТяжёлыеДоМ = Math.Round(request.Summary.HeavyDistBefore, 1),
            ТяжёлыеПослеМ = Math.Round(request.Summary.HeavyDistAfter, 1),
            ПарыСоседниеДо = request.Summary.CoPairsAdjacentBefore,
            ПарыСоседниеПосле = request.Summary.CoPairsAdjacentAfter,
            ЗаторДоПроц = Math.Round(request.Before.CongestionDelayPercent, 2),
            ЗаторПослеПроц = Math.Round(request.After.CongestionDelayPercent, 2),
            ЗаказовСобрано = request.After.CompletedOrders,
            ЗаказовВЧасНаПикера = Math.Round(request.After.OrdersPerPickerHour, 1)
        }, Json) + "\n\nОбъясни результат одним абзацем.";

    /// <summary>Честный шаблон из тех же чисел — работает без сети и без токена</summary>
    private static string BuildTemplate(ExplainRequestDto request)
    {
        var s = request.Summary;
        var before = request.Before;
        var after = request.After;
        var improvement = Math.Round(request.DistanceImprovementPercent, 0);

        var parts = new List<string>
        {
            $"Оптимизация переставила {s.MovedSkus} {SkuPlural(s.MovedSkus)} и сократила пробег на {improvement}% " +
            $"— с {before.AverageDistanceMeters:0} до {after.AverageDistanceMeters:0} метров на заказ."
        };

        if (s.HeroDistBefore > 0 && s.HeroDistAfter < s.HeroDistBefore)
        {
            parts.Add($"Ходовые товары теперь в среднем в {s.HeroDistAfter:0} м от упаковки вместо {s.HeroDistBefore:0} м.");
        }

        if (s.HeavyDistBefore > 0 && s.HeavyDistAfter < s.HeavyDistBefore)
        {
            parts.Add($"Тяжёлые — в {s.HeavyDistAfter:0} м вместо {s.HeavyDistBefore:0} м, их нести ближе.");
        }

        if (s.CoPairsAdjacentAfter > s.CoPairsAdjacentBefore)
        {
            parts.Add($"Частые пары товаров легли в соседние слоты: {s.CoPairsAdjacentAfter} против {s.CoPairsAdjacentBefore}.");
        }

        parts.Add($"Заторы: {Fmt(before.CongestionDelayPercent, "0.##")}% → {Fmt(after.CongestionDelayPercent, "0.##")}% времени пикеров.");
        parts.Add($"За смену собрано {after.CompletedOrders} заказов, пропускная способность — {Fmt(after.OrdersPerPickerHour, "0.0")} в час на пикера.");

        return string.Join(' ', parts);
    }
}