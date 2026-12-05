using Microsoft.Extensions.AI;
using X5DsMapf.Db.Entity;
using X5DsMapf.Services.Assistant.Models;

namespace X5DsMapf.Tests.Mocks;

/// <summary>
/// Клиенты моделей для тестов: какую бы строку справочника ни выбрал ход,
/// отвечает одна и та же записанная модель. Кого спросили — видно по <see cref="Asked"/>
/// </summary>
public class FakeModelChatClients(IChatClient chat) : IModelChatClients
{
    public List<AiModel> Asked { get; } = [];

    public IChatClient For(AiModel model)
    {
        Asked.Add(model);

        return chat;
    }
}
