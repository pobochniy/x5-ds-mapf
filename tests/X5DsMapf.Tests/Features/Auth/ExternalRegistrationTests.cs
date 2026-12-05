using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using X5DsMapf.Db.Entity;
using X5DsMapf.Shared.Dto;
using X5DsMapf.Shared.Enums;
using X5DsMapf.Tests.Arranges;
using X5DsMapf.Tests.Asserts;
using X5DsMapf.Tests.EntityBuilders;

namespace X5DsMapf.Tests.Features.Auth;

/// <summary>
/// Заведение аккаунта входом Telegram там, где держат уникальные индексы
/// (спец. accounts, 3 и 4.2): логин после отвязки входа занят прежним аккаунтом,
/// а одновременные первые входы одним Telegram упираются в индекс площадки.
/// Все тесты и так на настоящем PostgreSQL — класс отдельный ради темы
/// </summary>
public class ExternalRegistrationTests
{
    private const long MashaTelegramId = 555000999;

    private Task<(HttpClient client, ApplicationContext db)> Client(Action<ApplicationContext>? arrange = null) =>
        Given.ApiClient(arrange);

    private static ExternalCodeDto TelegramCode(string? userName = null) => new()
    {
        Code = new TelegramLoginBuilder().WithUserId(MashaTelegramId).WithUsername(userName).Build(),
        State = TelegramLoginBuilder.DefaultNonce
    };

    /// <summary>Олег когда-то пришёл из Telegram и отвязал его: логин <c>tg&lt;id&gt;</c> остался у него</summary>
    private X5DsMapf.Db.Entity.Profile OlegWhoUnlinkedTelegram() =>
        new UserBuilder($"tg{MashaTelegramId}").WithContacts("oleg@example.com", "+79990000001").Please().profile;

    /// <summary>Без <c>@username</c> и с занятым <c>tg&lt;id&gt;</c> — следующий свободный</summary>
    [Fact]
    public async Task UnlinkedTelegramSignsUpAgainWithFreeLogin()
    {
        var oleg = OlegWhoUnlinkedTelegram();
        var (client, db) = await Client(x => x.Profiles.Add(oleg));

        var response = await client.PostAsJsonAsync("/api/Auth/TelegramLogin", TelegramCode());

        await response.ShouldBeSuccessful();
        var result = await response.Content.ReadFromJsonAsync<AuthenticationResultDto>();
        Assert.True(result!.IsNewAccount);
        Assert.NotEqual(oleg.Id, result.Profile.Id);
        Assert.Equal($"tg{MashaTelegramId}_2", result.Profile.UserName);
        Assert.Equal(2, await db.Profiles.CountAsync());
    }

    /// <summary>
    /// Хвост ищется дальше занятых: <c>_2</c> тоже занят — <c>_3</c>. Занятость — без учёта
    /// регистра (<c>citext</c>, 4.1): <c>TG…_2</c> занимает <c>tg…_2</c>
    /// </summary>
    [Fact]
    public async Task FallbackSkipsTakenSuffixes()
    {
        var oleg = OlegWhoUnlinkedTelegram();
        var vasya = new UserBuilder($"TG{MashaTelegramId}_2").WithContacts("vasya@example.com", "+79990000002").Please().profile;
        var (client, _) = await Client(x => x.Profiles.AddRange(oleg, vasya));

        var response = await client.PostAsJsonAsync("/api/Auth/TelegramLogin", TelegramCode());

        await response.ShouldBeSuccessful();
        var result = await response.Content.ReadFromJsonAsync<AuthenticationResultDto>();
        Assert.Equal($"tg{MashaTelegramId}_3", result!.Profile.UserName);
    }

    /// <summary>
    /// <c>_</c> в шаблоне поиска занятых — не «любой символ»: <c>tg…x2</c> не занимает <c>tg…_2</c>
    /// </summary>
    [Fact]
    public async Task FallbackTreatsUnderscoreLiterally()
    {
        var oleg = OlegWhoUnlinkedTelegram();
        var vasya = new UserBuilder($"tg{MashaTelegramId}x2").WithContacts("vasya@example.com", "+79990000002").Please().profile;
        var (client, _) = await Client(x => x.Profiles.AddRange(oleg, vasya));

        var response = await client.PostAsJsonAsync("/api/Auth/TelegramLogin", TelegramCode());

        var result = await response.Content.ReadFromJsonAsync<AuthenticationResultDto>();
        Assert.Equal($"tg{MashaTelegramId}_2", result!.Profile.UserName);
    }

    /// <summary>
    /// Двойной клик или две вкладки: одновременные первые входы одним Telegram заводят один
    /// аккаунт, и все входят в него, а не падают 500 на индексе <c>TelegramId</c> (4.2)
    /// </summary>
    [Fact]
    public async Task SimultaneousFirstTelegramSignInsShareOneAccount()
    {
        var (client, db) = await Client();

        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => client.PostAsJsonAsync("/api/Auth/TelegramLogin", TelegramCode("masha"))));

        foreach (var response in responses) await response.ShouldBeSuccessful();
        Assert.Equal(1, await db.Users.CountAsync(x => x.TelegramId == MashaTelegramId));
    }

    /// <summary>
    /// Один Telegram привязывают одновременно к двум аккаунтам: один привязывает, второму —
    /// просмотр слияния (опоздал на проверку) или отказ «вход занят» (упёрся в индекс),
    /// но не 500 индекса
    /// </summary>
    [Fact]
    public async Task SimultaneousLinkOfOneTelegramLinksOnlyOne()
    {
        var (olegToken, oleg) = new UserBuilder("Oleg").WithoutTelegram().Please();
        var (vasyaToken, vasya) = new UserBuilder("Vasya").WithoutTelegram().Please();
        var (client, db) = await Client(x => x.Profiles.AddRange(oleg, vasya));

        var responses = await Task.WhenAll(Link(client, olegToken), Link(client, vasyaToken));

        Assert.All(responses, x => Assert.True(x.IsSuccessStatusCode || x.StatusCode == HttpStatusCode.BadRequest));
        var linked = 0;
        foreach (var response in responses.Where(x => x.IsSuccessStatusCode))
        {
            if ((await response.Content.ReadFromJsonAsync<LinkResultDto>())!.Logins != null) linked++;
        }
        Assert.Equal(1, linked);
        Assert.Equal(1, await db.Users.CountAsync(x => x.TelegramId == MashaTelegramId));
    }

    private static Task<HttpResponseMessage> Link(HttpClient client, string token) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/Account/Link")
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) },
            Content = JsonContent.Create(new ExternalProofDto
            {
                Provider = ExternalProvider.Telegram,
                Code = new TelegramLoginBuilder().WithUserId(MashaTelegramId).Build(),
                State = TelegramLoginBuilder.DefaultNonce
            })
        });
}