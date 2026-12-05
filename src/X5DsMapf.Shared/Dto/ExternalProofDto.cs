using System.ComponentModel.DataAnnotations;
using X5DsMapf.Shared.Enums;

namespace X5DsMapf.Shared.Dto;

/// <summary>
/// Доказательство владения входом площадки (спец. accounts, 6 и 7.1): на сайте —
/// <c>id_token</c> окна «Log In with Telegram», в mini-app — подписанные параметры
/// запуска. Одно на привязку, развилку mini-app и на просмотр слияния
/// </summary>
public class ExternalProofDto
{
    [Required]
    public ExternalProvider? Provider { get; set; }

    /// <summary>Вход на сайте: Telegram — <c>id_token</c> окна входа</summary>
    public string? Code { get; set; }

    /// <summary><c>state</c> входа: у Telegram это <c>nonce</c> токена</summary>
    public string? State { get; set; }

    /// <summary>Mini-app Telegram: подписанный <c>initData</c></summary>
    public string? InitData { get; set; }
}

/// <summary>Тело <c>Account/Unlink</c> (раздел 6)</summary>
public class UnlinkDto
{
    [Required]
    public ExternalProvider? Provider { get; set; }
}
