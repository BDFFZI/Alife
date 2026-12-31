using System;
using System.Drawing;
using System.Threading.Tasks;

namespace Alife.Function.DeskPet;

public interface IDeskPetAnimation
{
    /// <summary>
    /// 走位并让动作对准目标。target 和 canStand 接收的候选角色中心均为屏幕逻辑像素。
    /// 完整播完返回 true，无法开始返回 false。中断应取消任务，避免调用方重复播放或结算。
    /// </summary>
    Task<bool> PlayAtAsync(string key, PointF target, Func<PointF, bool>? canStand = null);

    /// <summary>
    /// 在背景和前景之间持续播放。bounds 是两层图片在屏幕上的逻辑像素矩形，图片使用 data URI。
    /// 首帧可见后返回 true，无法开始返回 false。成功后若被拖走等操作中断，调用 interrupted。
    /// </summary>
    Task<bool> BeginPoseAsync(string pose, RectangleF bounds, string background, string foreground, Action interrupted);

    /// <summary>正常退出并恢复桌宠，完成后返回，不触发 interrupted。</summary>
    Task EndPoseAsync();
}
