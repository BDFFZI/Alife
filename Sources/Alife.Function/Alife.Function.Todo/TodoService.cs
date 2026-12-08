using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.MessageFilter;

namespace Alife.Function.Todo;

[Module("待办事项",
    "为 AI 提供任务规划与进度追踪能力，可添加、完成和清除待办事项，并在消息中自动附带当前待办清单。",
    editorUI: typeof(TodoServiceUI),
    defaultCategory: "Alife 官方/实用工具")]
public class TodoService(
    XmlFunctionCaller functionCaller,
    StorageSystem storageSystem,
    MessageFilterService messageFilterService,
    Interactor<TodoService> interactor) :
    ChatBehaviour,
    IConfigurable<TodoServiceConfig>
{
    public TodoServiceConfig Configuration { get; set; } = null!;
    public IReadOnlyList<TodoItem> Items => manager.Items;
    public int ReminderCountdownSeconds
    {
        get
        {
            if (manager.Items.Count == 0)
                return 0;

            return Math.Max(0, EffectiveReminderIntervalSeconds - (int)idleSeconds);
        }
    }

    public void ReplaceTodos(IEnumerable<TodoItem> items)
    {
        manager.Load(items);
        SaveTodo();
    }

    [XmlFunction(FunctionMode.OneShot)]
    public void TodoAdd(string content)
    {
        TodoItem item = manager.Add(content);
        SaveTodo();
        interactor.Poke($"已添加待办：{item.Content}");
        resendList = true;
    }

    [XmlFunction(FunctionMode.OneShot)]
    public void TodoComplete([Description("待办序号，从1开始")] int index)
    {
        TodoItem item = manager.Complete(index);
        SaveTodo();
        interactor.Poke($"已完成待办：{item.Content}");
        resendList = true;
    }

    [XmlFunction(FunctionMode.OneShot)]
    public void TodoClear(TodoClearMode cleanRange = TodoClearMode.Completed)
    {
        manager.Clear(cleanRange);
        SaveTodo();

        string list = manager.Format();
        interactor.Poke("已清理待办事项" + (string.IsNullOrEmpty(list) ? "" : $"，还剩代办：\n{list}"));
    }

    readonly TodoManager manager = new();
    bool resendList; //列表是否需要重新发送（例如修改后要更新）
    float idleSeconds;

    int EffectiveReminderIntervalSeconds => Math.Max(1, Configuration.ReminderIntervalSeconds);

    protected override Task OnAwake()
    {
        LoadTodo();
        messageFilterService.AddMessageReplyGuidance(OnGuidance, DestroyCancellationToken);
        ChatBot.ChatFinished += OnChatFinished;

        XmlHandler xmlHandler = new(this) {
            Description = "当用户向你发起需求，例如功能开发，分析检索内容，等各种任务时，请养成一个良好科学的解题习惯。比如先收集资料明确需求，然后分析拆解实现步骤，再用待办事项功能规划好你的计划，然后逐步执行它，从而大幅提高你完成任务的成功率。",
        };
        functionCaller.RegisterHandler(xmlHandler, cancellationToken: DestroyCancellationToken);

        return Task.CompletedTask;
    }
    protected override Task OnUpdate()
    {
        //空闲主动发送
        if (manager.Items.Count == 0)
        {
            idleSeconds = 0;
        }
        else
        {
            idleSeconds += UpdateContext.DeltaTime;
            if (idleSeconds > EffectiveReminderIntervalSeconds)
            {
                idleSeconds = 0;
                interactor.Poke("你尚有未完成或未清除的待办事项，请继续处理。");
            }
        }

        return Task.CompletedTask;
    }
    protected override Task OnDestroy()
    {
        ChatBot.ChatFinished -= OnChatFinished;

        return Task.CompletedTask;
    }

    string OnGuidance()
    {
        resendList = false;
        return GetTodoGuidance();

        string GetTodoGuidance()
        {
            string list = manager.Format();
            if (string.IsNullOrEmpty(list))
                return "";

            return string.IsNullOrEmpty(list)
                ? ""
                : list + "\n(请完成你的代办事项，如果已全部完成，请清除他们)";
        }
    }

    void OnChatFinished(ChatContext _)
    {
        idleSeconds = 0;

        if (resendList) //列表过时，需要立即重新发送
            interactor.Poke(OnGuidance());
    }

    void LoadTodo()
    {
        manager.Load(storageSystem.GetObject<List<TodoItem>>(GetStoragePath()));
    }
    void SaveTodo()
    {
        storageSystem.SetObject(GetStoragePath(), manager.Snapshot());
    }
    string GetStoragePath()
    {
        return $"{Character.StorageKey}/Todo";
    }
}
