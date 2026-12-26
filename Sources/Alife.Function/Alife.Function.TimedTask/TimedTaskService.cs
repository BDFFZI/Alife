using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.SystemEvent;

[Module(
    "定时任务",
    "为AI提供等待与定点报时功能，用于主动控制日程、保持活跃。",
    defaultCategory: "Alife 官方/基础能力",
    EditorUI = typeof(TimedTaskServiceUI))]
public class TimedTaskService(
    XmlFunctionCaller functionCaller,
    Interactor<TimedTaskService> interactor,
    ISystemEventService? systemEvent = null) :
    ChatBehaviour,
    IConfigurable<TimedTaskServiceConfig>
{
    public TimedTaskServiceConfig Configuration { get; set; } = null!;

    public DateTime NextReportTime => pointTimerTime; //暴露给UI的数据
    public string Remark => pointTimerRemark; //暴露给UI的数据

    [XmlFunction(FunctionMode.OneShot)]
    [Description("本轮结束后立即继续行动")]
    public async Task Continue()
    {
        interactor.Poke("已触发Continue");
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("等待几秒再继续行动")]
    public async Task Await(int second, CancellationToken cancellationToken)
    {
        if (second > 60)
            throw new Exception($"不支持等待超过60秒，长时间等待请使用<{nameof(Awake)}>模拟");

        await Task.Delay(second * 1000, cancellationToken);

        interactor.Poke("Await已完成");
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("在指定时间继续行动")]
    public void Awake([Description("格式为ISO-8601")] DateTime time, string remark = "")
    {
        pointTimerTime = time;
        pointTimerRemark = remark;

        interactor.Poke($"已在 {time} 设置事件");
    }

    DateTime pointTimerTime = DateTime.MaxValue;
    string pointTimerRemark = "";

    protected override Task OnAwake()
    {
        XmlHandler xmlHandler = new(this) {
            Description = "使用此工具来主动控制你的行动时机（例如speak之类的函数通常不会回调，借用此工具即可避免自身行动中断）",
            Explanation = Configuration.Explanation
        };
        functionCaller.RegisterHandler(xmlHandler, cancellationToken: DestroyCancellationToken);

        return Task.CompletedTask;
    }
    protected override Task OnUpdate()
    {
        if (DateTime.Now > pointTimerTime)
        {
            interactor.Poke($"Awake报点：{pointTimerRemark}");
            pointTimerTime = DateTime.MaxValue; //关闭定时提醒
            systemEvent?.ResetScheduledWake(); //触发时重置系统报点
        }

        return Task.CompletedTask;
    }
}