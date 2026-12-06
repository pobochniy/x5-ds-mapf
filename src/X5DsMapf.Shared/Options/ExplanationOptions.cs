namespace X5DsMapf.Shared.Options;

/// <summary>
/// ИИ-объяснение результата оптимизации выкладки — фича витрины для жюри: после
/// «До / После» один абзац живым языком объясняет, что переставили и почему пробег
/// упал. Своя секция, а не ключи ассистента: здесь не нужны ни инструменты, ни треды,
/// ни лимиты пространства — один chat-completion на результат оптимизации.
///
/// Токен приезжает из локального секрета (не в git): в демо-репозитории и в demo-compose
/// <see cref="ApiKey"/> пуст, и объяснение строится честным шаблоном из тех же чисел;
/// задан <see cref="ApiKey"/> — фразу генерирует LLM, при сбое сети/таймауте — откат
/// на шаблон (демо не должно падать из-за нейросети).
/// </summary>
public class ExplanationOptions
{
    /// <summary>OpenAI-совместимый эндпоинт chat completions (подойдёт и DeepSeek, и любой прокси)</summary>
    public string Endpoint { get; set; } = "https://api.openai.com/v1/chat/completions";

    /// <summary>Bearer-токен; пустой — фолбэк на шаблон без сети</summary>
    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = "gpt-4o-mini";

    /// <summary>Потолок на LLM-вызов: дольше — ждём шаблон, а не виснем</summary>
    public int TimeoutSeconds { get; set; } = 20;
}