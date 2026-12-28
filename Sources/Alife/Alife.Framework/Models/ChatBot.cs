using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using ChatMessageContent = Microsoft.SemanticKernel.ChatMessageContent;

namespace Alife.Framework;

public struct ChatContext
{
    public string UserMessage { get; init; }
    public string AIMessage { get; init; }
    public CancellationToken CancellationToken { get; init; }
}

public struct ChatResult
{
    public string AIThinking { get; init; }
    public string AIMessage { get; init; }
    public Exception? Exception { get; init; }
}

[System.ComponentModel.DisplayName("对话核心")]
public class ChatBot : IAsyncDisposable
{
    public const string PokeMessageTag = "[系统推送消息]";

    public event Func<string, string>? PokeSend; //Poke消息过滤
    public event Func<string, string>? ChatSend; //消息过滤
    public event Action<ChatMessageContent>? ChatContentSend; //消息发送后

    public event Action<string>? ChatSent; //消息发送后
    public event Action<string>? ChatReceived; //接收到消息
    public event Action<string>? ReasoningReceived; //接收到思考消息
    public event Action? ChatOver; //接收结束

    public event Action<ChatMessageContent>? ChatHistoryAdd; //对话产生的消息块（如果手动插入且不更新结束索引，则也将记录）
    public event Action<Exception>? ChatExceptionThrow; //对话中出现的异常

    public event Action<ChatContext>? ChatFinished; //对话结束
    public event Func<ChatContext, Task>? ChatFinishedAsync; //对话结束(异步)

    public event Action? ChatHistoryEditing; //对话被请求（信号量首次被锁住）
    public event Action? ChatHistoryEdited; //对话已释放（信号量完全解锁）

    public bool IsChatOccupied => chatSemaphore.CurrentCount == 0;
    public bool IsChatHistoryOccupied => chatHistorySemaphore.CurrentCount == 0;
    public OccupationNotepad ResourceOccupiedReason { get; set; } = new();
    public IReadOnlyList<ChatMessageContent> ChatHistory => chatHistorySnapshot;
    public CancellationTokenSource ChatBreakTokenSource => chatBreakSource;
    public ILanguageModel? LanguageModel { get => languageModel; set => languageModel = value; }

    public async Task EditChatHistoryAsync(Func<ChatHistoryAgentThread, Task> action, string reason)
    {
        await chatHistorySemaphore.WaitAsync();
        AlifeUtility.SafeInvoke(() => ChatHistoryEditing?.Invoke());
        try
        {
            using (ResourceOccupiedReason.Rent(reason))
                await action(chatHistoryAgentThread);
            chatHistorySnapshot = [.. chatHistoryAgentThread.ChatHistory];
            lastContentIndex = chatHistoryAgentThread.ChatHistory.Count;
        }
        finally
        {
            chatHistorySemaphore.Release();
            AlifeUtility.SafeInvoke(() => ChatHistoryEdited?.Invoke());
        }
    }

    /// <summary>
    /// 除非你明确的知道当前没有在嵌套的编辑对话历史，否则不要使用此函数，因为这容易造成死锁。建议使用async版本。
    /// </summary>
    /// <param name="action"></param>
    /// <param name="reason"></param>
    public void EditChatHistory(Action<ChatHistoryAgentThread> action, string reason)
    {
        chatHistorySemaphore.Wait();
        AlifeUtility.SafeInvoke(() => ChatHistoryEditing?.Invoke());
        try
        {
            using (ResourceOccupiedReason.Rent(reason))
                action(chatHistoryAgentThread);
            chatHistorySnapshot = [.. chatHistoryAgentThread.ChatHistory];
            lastContentIndex = chatHistoryAgentThread.ChatHistory.Count;
        }
        finally
        {
            chatHistorySemaphore.Release();
            AlifeUtility.SafeInvoke(() => ChatHistoryEdited?.Invoke());
        }
    }

    public async Task<ChatResult> ChatAsync(ChatMessageContent message, bool breakLast = true)
    {
        CancellationToken cancellationToken;

        lock (this)
        {
            if (breakLast)
                chatBreakSource.Cancel(); //打断上一次的聊天
            chatBreakSource = new CancellationTokenSource();
            cancellationToken = chatBreakSource.Token;
        }

        List<KernelContent>? temporaryAttachments = null;
        await chatSemaphore.WaitAsync(cancellationToken);
        try
        {
            lock (pokeQueueLock)
                temporaryAttachments = FlashPoke(message);

            using (ResourceOccupiedReason.Rent("准备对话"))
            {
                //预处理用户消息
                {
                    if (ChatContentSend != null)
                    {
                        foreach (Action<ChatMessageContent> func in ChatContentSend.GetInvocationList().Cast<Action<ChatMessageContent>>())
                        {
                            try
                            {
                                func(message);
                            }
                            catch (Exception ex)
                            {
                                AlifeLog.LogError(ex);
                            }
                        }
                    }

                    if (ChatSend != null)
                    {
                        foreach (Func<string, string> func in ChatSend.GetInvocationList().Cast<Func<string, string>>())
                        {
                            try
                            {
                                message.Content = func(message.Content ?? "");
                            }
                            catch (Exception ex)
                            {
                                AlifeLog.LogError(ex);
                            }
                        }
                    }
                }

                //装载用户消息
                await EditChatHistoryAsync(thread => {
                    thread.ChatHistory.Add(message);
                    ChaseChatHistory(thread);
                    return Task.CompletedTask;
                }, "装载用户消息");

                //触发发送事件
                try
                {
                    ChatSent?.Invoke(message.Content ?? "");
                }
                catch (Exception ex)
                {
                    AlifeLog.LogError(ex);
                }
            }

            ChatResult chatResult = new() { Exception = new Exception("未知错误") };
            using (ResourceOccupiedReason.Rent("执行对话"))
            {
                await EditChatHistoryAsync(async thread => {
                    if (languageModel == null)
                    {
                        chatResult = new ChatResult {
                            AIMessage = "",
                            AIThinking = "",
                            Exception = new Exception("未检测到可用的语言模型")
                        };
                        return;
                    }

                    chatResult = await languageModel.ChatStreamingAsync(
                        thread,
                        text => {
                            try
                            {
                                ChatReceived?.Invoke(text);
                            }
                            catch (Exception e)
                            {
                                AlifeLog.LogError(e);
                            }
                        },
                        think => {
                            try
                            {
                                ReasoningReceived?.Invoke(think);
                            }
                            catch (Exception e)
                            {
                                AlifeLog.LogError(e);
                            }
                        },
                        cancellationToken
                    );
                    ChaseChatHistory(thread);
                }, "接收回复");
            }

            using (ResourceOccupiedReason.Rent("完成对话"))
            {
                //对话通讯结束
                try
                {
                    ChatOver?.Invoke();
                }
                catch (Exception e)
                {
                    AlifeLog.LogError(e);
                }

                if (chatResult.Exception != null)
                {
                    try
                    {
                        ChatExceptionThrow?.Invoke(chatResult.Exception);
                    }
                    catch (Exception ex)
                    {
                        AlifeLog.LogError(ex);
                    }
                }

                //对话完全结束
                {
                    ChatContext chatContext = new() {
                        UserMessage = message.Content ?? "",
                        AIMessage = chatResult.AIMessage,
                        CancellationToken = cancellationToken,
                    };

                    if (ChatFinishedAsync != null)
                    {
                        try
                        {
                            await Task.WhenAll(ChatFinishedAsync.GetInvocationList()
                                .Cast<Func<ChatContext, Task>>()
                                .Select(func => func(chatContext)));
                        }
                        catch (Exception e)
                        {
                            AlifeLog.LogError(e);
                        }
                    }

                    try
                    {
                        ChatFinished?.Invoke(chatContext);
                    }
                    catch (Exception ex)
                    {
                        AlifeLog.LogError(ex);
                    }
                }
            }

            return chatResult;
        }
        finally
        {
            try
            {
                if (temporaryAttachments != null)
                    await EditChatHistoryAsync(_ => {
                        foreach (KernelContent item in temporaryAttachments)
                            message.Items.Remove(item);
                        return Task.CompletedTask;
                    }, "移除临时附件");
            }
            finally
            {
                chatSemaphore.Release();
            }
        }

        void ChaseChatHistory(ChatHistoryAgentThread agentThread)
        {
            for (; lastContentIndex < agentThread.ChatHistory.Count; lastContentIndex++)
            {
                try
                {
                    ChatHistoryAdd?.Invoke(agentThread.ChatHistory[lastContentIndex]);
                }
                catch (Exception e)
                {
                    AlifeLog.LogError(e);
                }
            }
        }
    }
    public Task<ChatResult> ChatAsync(string message, bool breakLast = true)
    {
        return ChatAsync(new ChatMessageContent(AuthorRole.User, message), breakLast);
    }
    public void Chat(string content)
    {
        Chat(new ChatMessageContent(AuthorRole.User, content));
    }
    public async void Chat(ChatMessageContent message)
    {
        try
        {
            await ChatAsync(message);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            AlifeLog.LogError(e);
        }
    }
    public void Poke(string message)
    {
        lock (pokeQueueLock)
        {
            if (HasPokeText(message))
                return; //去除重复消息
            EnqueuePoke(new TextContent(message), false);
        }
    }
    public void Poke(ChatMessageContent message, bool temporary = true)
    {
        lock (pokeQueueLock)
        {
            if (message.Items.All(item => item is TextContent) && HasPokeText(message.Content))
                return; //去除重复消息

            foreach (KernelContent item in message.Items)
                EnqueuePoke(item, temporary);
        }
    }

    ILanguageModel? languageModel;
    //上下文
    readonly ChatHistoryAgentThread chatHistoryAgentThread = new();
    readonly SemaphoreSlim chatHistorySemaphore = new(1, 1);
    List<ChatMessageContent> chatHistorySnapshot = new();
    int lastContentIndex;
    //对话
    readonly Queue<(KernelContent Content, bool Temporary)> pokeQueue = new();
    readonly Lock pokeQueueLock = new();
    readonly SemaphoreSlim chatSemaphore = new(1, 1);
    CancellationTokenSource chatBreakSource = new();
    //计时器
    readonly CancellationTokenSource cancelTimerSource = new();
    DateTime lastPokeTime;

    public ChatBot()
    {
        StartPokePusher(0.5f, cancelTimerSource.Token);
    }
    public async ValueTask DisposeAsync()
    {
        await cancelTimerSource.CancelAsync();
        await chatBreakSource.CancelAsync();
        chatSemaphore.Dispose();
        chatBreakSource.Dispose();
        cancelTimerSource.Dispose();
    }

    bool HasPokeText(string? message) =>
        pokeQueue.Any(entry => entry.Content is TextContent text && text.Text == message);

    void EnqueuePoke(KernelContent content, bool temporary)
    {
        if (pokeQueue.Count > 11)
            pokeQueue.Dequeue(); //消息过多，丢失早期消息

        pokeQueue.Enqueue((content, temporary));
        lastPokeTime = DateTime.Now; //重新计时，防止后续还有Poke
    }
    List<KernelContent>? FlashPoke(ChatMessageContent message)
    {
        if (pokeQueue.Count == 0)
            return null;

        List<KernelContent>? temporaryAttachments = null;
        StringBuilder pokeTextBuilder = new();
        while (pokeQueue.Count > 0)
        {
            (KernelContent item, bool temporary) = pokeQueue.Dequeue();
            if (item is TextContent textContent)
            {
                if (string.IsNullOrEmpty(textContent.Text))
                    continue;
                pokeTextBuilder.AppendLine(textContent.Text);
            }
            else if (languageModel?.SupportsMultimodal(item.GetType()) != true)
            {
                pokeTextBuilder.AppendLine(item is ImageContent
                    ? "当前语言模型不支持图片输入。"
                    : "当前语言模型不支持此附件类型。");
            }
            else
            {
                message.Items.Add(item);
                if (temporary)
                    (temporaryAttachments ??= new()).Add(item);
            }
        }

        string pokeText = pokeTextBuilder.ToString().Trim();

        if (PokeSend != null)
        {
            try
            {
                foreach (Func<string, string> pokeSend in PokeSend.GetInvocationList().Cast<Func<string, string>>())
                    pokeText = pokeSend.Invoke(pokeText);
            }
            catch (Exception ex)
            {
                AlifeLog.LogError(ex);
            }
        }

        pokeText = $"{PokeMessageTag}\n{pokeText}";
        message.Content = string.IsNullOrEmpty(message.Content)
            ? pokeText
            : $"{message.Content}\n\n{pokeText}";
        return temporaryAttachments;
    }
    async void StartPokePusher(float debounceTime, CancellationToken cancellationToken = default)
    {
        try
        {
            TimeSpan timeSpan = TimeSpan.FromSeconds(debounceTime);
            while (!cancellationToken.IsCancellationRequested)
            {
                if (!IsChatOccupied && DateTime.Now - lastPokeTime > timeSpan && HasPoke())
                    Chat("");

                await Task.Delay(timeSpan, cancellationToken);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Console.WriteLine(e);
        }

        bool HasPoke()
        {
            lock (pokeQueueLock)
                return pokeQueue.Count > 0;
        }
    }
}
