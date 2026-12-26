using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace Alife.Function.Language.OpenAI;

public static class AlifeContentQueue
{
    public static void Add(ChatBot chatBot, KernelContent content, bool isTemp)
    {
        if (!CanSend(chatBot, content))
            throw new InvalidOperationException(UnsupportedMessage(content));

        var contents = Queues.GetOrCreateValue(chatBot);
        lock (contents)
            contents.Add((content, isTemp));
    }

    // 在 XML 函数及本轮对话全部结束后发送多模态内容。
    public static void Flash(ChatBot chatBot)
    {
        var contents = Queues.GetOrCreateValue(chatBot);
        ChatMessageContent message = new(AuthorRole.User, "");
        List<KernelContent> tempContents = new();
        lock (contents)
        {
            if (contents.Count == 0)
                return;
            foreach ((KernelContent content, bool isTemp) in contents)
            {
                message.Items.Add(content);
                if (content is not TextContent)
                    message.Content += isTemp ? "[多模态内容(临时)]" : "[多模态内容]";
                if (isTemp)
                    tempContents.Add(content);
            }
            contents.Clear();
        }

        _ = SendAsync(chatBot, message, tempContents);
    }
    static bool CanSend(ChatBot chatBot, KernelContent content) =>
        content is TextContent || chatBot.LanguageModel?.SupportsMultimodal(content.GetType()) == true;

    static string UnsupportedMessage(KernelContent content) =>
        $"当前角色的语言模型未启用对应的多模态输入（{content.GetType().Name}），请检查语言模型配置。";

    static async Task SendAsync(ChatBot chatBot, ChatMessageContent message, List<KernelContent> tempContents)
    {
        bool failed = false;
        chatBot.ChatContentSend += CheckBeforeSend;
        chatBot.ChatExceptionThrow += OnChatException;
        chatBot.ChatFinishedAsync += Cleanup;

        try
        {
            ChatResult result = await chatBot.ChatAsync(message, false);
            if (result.Exception is not null and not OperationCanceledException)
                chatBot.Poke("多模态内容加载失败：" + result.Exception.Message);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            AlifeLog.LogError(e);
        }
        finally
        {
            Unsubscribe();
        }

        void CheckBeforeSend(ChatMessageContent outgoing)
        {
            if (!ReferenceEquals(outgoing, message))
                return;

            // 排队过程中角色配置可能更新，实际发送前再次检查。
            KernelContent? unsupportedContent = outgoing.Items.FirstOrDefault(content => !CanSend(chatBot, content));
            if (unsupportedContent == null)
                return;

            outgoing.Items.Clear();
            outgoing.Content = UnsupportedMessage(unsupportedContent);
        }
        void OnChatException(Exception _)
        {
            failed = chatBot.ChatHistory.Contains(message);
        }

        Task Cleanup(ChatContext _)
        {
            // 可能已有另一轮对话排队，不能在本条消息实际发送前删除图片。
            if (!chatBot.ChatHistory.Contains(message))
                return Task.CompletedTask;

            Unsubscribe();
            if (!failed && tempContents.Count == 0)
                return Task.CompletedTask;

            // ChatFinishedAsync 被 ChatBot 等待，确保下一轮对话开始前完成清理。
            return chatBot.EditChatHistoryAsync(thread => {
                if (failed)
                    thread.ChatHistory.Remove(message);
                else
                    foreach (KernelContent content in tempContents)
                        message.Items.Remove(content);
                return Task.CompletedTask;
            }, "移除多模态资源");
        }

        void Unsubscribe()
        {
            chatBot.ChatContentSend -= CheckBeforeSend;
            chatBot.ChatExceptionThrow -= OnChatException;
            chatBot.ChatFinishedAsync -= Cleanup;
        }
    }

    static readonly ConditionalWeakTable<ChatBot, List<(KernelContent, bool)>> Queues = new();
}
