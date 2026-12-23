using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

[assembly: InternalsVisibleTo("Alife.Test.QChat")]

namespace Alife.Function.QChat;

public interface IOneBotClient : IAsyncDisposable
{
    event Action<OneBotBaseEvent>? EventReceived;

    string Name { get; }
    long BotId { get; }
    long OwnerId { get; }
    string Instructions { get; }
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken cancellationToken);
    Task SendPrivateMessage(long userId, string message);
    Task SendGroupMessage(long groupId, string message);
    Task UploadPrivateFile(long userId, string filePath, string name);
    Task UploadGroupFile(long groupId, string filePath, string name);
}

// 只有开放 OneBot 查询接口的后端才提供转发、历史和文件查询。
public interface IOneBotApi : IOneBotClient
{
    Task<T?> CallActionAsync<T>(string action, object? @params = null);
}
