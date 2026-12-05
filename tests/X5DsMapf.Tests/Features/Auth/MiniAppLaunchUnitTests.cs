using X5DsMapf.Api.Extensions.Auth;
using X5DsMapf.Services.Services;
using X5DsMapf.Shared.Options;
using X5DsMapf.Tests.EntityBuilders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace X5DsMapf.Tests.Features.Auth;

/// <summary>
/// Подпись и свежесть параметров запуска mini-app (спец. accounts, 5.6). Юнит-тестом,
/// а не через API: тестовый хост работает в Development, где подпись Telegram не
/// проверяется — проверять здесь нужно именно боевой путь
/// </summary>
public class MiniAppLaunchUnitTests
{
    private const string BotToken = "123456:ABC-DEF1234ghIkl-zyx57W2v1u123ew11";

    private static MiniAppLaunch Launch()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Telegram:BotToken"] = BotToken })
            .Build();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Release");

        return new MiniAppLaunch(
            new TelegramService(configuration),
            Options.Create(new AccountOptions()),
            environment.Object,
            NullLogger<MiniAppLaunch>.Instance);
    }

    [Fact]
    public void AcceptsFreshTelegramSignature()
    {
        var initData = new TelegramInitDataBuilder().WithUserId(42).WithBotToken(BotToken).Please();

        var user = Launch().Telegram(initData);

        Assert.Equal(42, user!.Id);
    }

    [Fact]
    public void RejectsStaleTelegramSignature()
    {
        var initData = new TelegramInitDataBuilder()
            .WithBotToken(BotToken)
            .SignedAt(DateTimeOffset.UtcNow.AddDays(-1).AddMinutes(-1))
            .Please();

        Assert.Null(Launch().Telegram(initData));
    }

    [Fact]
    public void RejectsForeignTelegramSignature()
    {
        var initData = new TelegramInitDataBuilder().WithBotToken("999:other-bot").Please();

        Assert.Null(Launch().Telegram(initData));
    }
}