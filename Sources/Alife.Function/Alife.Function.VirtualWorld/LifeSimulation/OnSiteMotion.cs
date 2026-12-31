using System;
using System.Drawing;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal readonly record struct OnSiteMotion(string Key, float Height);

internal sealed partial class SimulationWorld
{
    internal Task<bool> PlayAtAsync(ChatActivity chat, WorldDrop drop, OnSiteMotion motion)
    {
        RectangleF bounds = DesktopBounds(drop);
        PointF target = new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height * motion.Height);
        return PlayAtAsync(chat, drop, motion.Key, target);
    }

    internal Task<bool> PlayAtAsync(ChatActivity chat, WorldDrop drop, string key, PointF target)
    {
        if (FindPetAnimation(chat) is not { } pet) return Task.FromResult(false);
        Size screen = application.GetScreenSize();
        float dpi = application.GetDpiScale();
        // 按 WorldPlatform.IsNear 的归一化距离预筛站位，落地仍由世界检查实际位置。
        bool CanStand(PointF center)
        {
            double dx = (double)(center.X * dpi) / screen.Width - drop.X;
            double dy = (double)(center.Y * dpi) / screen.Height - drop.Y;
            return dx * dx + dy * dy <= .16 * .16;
        }
        return pet.PlayAtAsync(key, target, CanStand);
    }

    // 动画只跟随作业，不按播放次数结算。同一点直接续播，避免中间切回待机。
    async Task RepeatMotionAsync(ChatActivity chat, WorldDrop drop, OnSiteMotion motion, Func<bool> active, Action interrupt)
    {
        string actor = chat.Character.Name;
        try
        {
            while (stop.IsCancellationRequested == false && active())
            {
                await platform.LocateAsync(actor);
                if (active() == false || platform.IsNear(actor, drop.WorldId, drop.X, drop.Y) == false) return;
                try
                {
                    Task<bool> cycle = PlayAtAsync(chat, drop, motion);
                    bool synchronous = cycle.IsCompleted;
                    if (await cycle == false) return;
                    if (synchronous) await Task.Delay(500, stop.Token);
                }
                catch (InvalidOperationException) { await Task.Delay(500, stop.Token); } // 桌宠被其他短动作占用
            }
        }
        catch (OperationCanceledException)
        {
            if (stop.IsCancellationRequested == false && active()) interrupt();
        }
        catch (Exception error) { AlifeLog.LogError(error); }
    }
}
