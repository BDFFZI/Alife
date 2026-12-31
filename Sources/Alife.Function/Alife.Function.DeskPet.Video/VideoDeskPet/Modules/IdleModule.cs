using System;
using System.Diagnostics;
using System.Drawing;
using System.Numerics;

namespace Alife.Function.DeskPet;

internal sealed class IdleModule(VideoDeskPetPack data, bool walk, int width, float home, long started)
{
    public string? Motion { get; private set; }
    public MoveRequest? Stroll { get; private set; }

    public void Finish(string? key, long now)
    {
        if (Motion != key) return;
        Motion = null;
        idleSince = now;
    }

    public void Update(VideoDeskPetPhysics pet, RectangleF area, long now, bool busy, bool resetHome)
    {
        if (busy || pet.IsResting == false)
        {
            idleSince = now;
            Motion = null;
            Stroll = null;
        }
        else if (Motion == null && Stroll == null && Stopwatch.GetElapsedTime(idleSince, now).TotalSeconds >= idleDelay)
            Choose(pet.Position, area, now);

        if (Stroll?.Advance(pet, now) == true)
        {
            Stroll = null;
            idleSince = now;
        }
        if (pet.IsResting == false || resetHome) homeX = pet.Position.X;
    }

    readonly bool canWalk = walk && data.Animations.ContainsKey("move");
    long idleSince = started;
    int idleDelay = Random.Shared.Next(8, 17);
    int lastIdle = -1;
    int motionsBeforeWalk = Random.Shared.Next(2);
    float homeX = home;

    void Choose(Vector2 position, RectangleF area, long now)
    {
        idleSince = now;
        idleDelay = Random.Shared.Next(8, 17);
        if (canWalk && (motionsBeforeWalk == 0 || data.IdleMotions is not { Length: > 0 }) &&
            StartStroll(position, area, now) is { } next)
        {
            Stroll = next;
            motionsBeforeWalk = Random.Shared.Next(1, 3);
        }
        else if (data.IdleMotions is { Length: > 0 } choices)
        {
            lastIdle = lastIdle < 0 || choices.Length == 1
                ? Random.Shared.Next(choices.Length)
                : (lastIdle + Random.Shared.Next(1, choices.Length)) % choices.Length;
            Motion = choices[lastIdle];
            if (motionsBeforeWalk > 0) motionsBeforeWalk--;
        }
    }

    MoveRequest? StartStroll(Vector2 start, RectangleF area, long now)
    {
        // 以最近一次放下或指令移动的位置为中心，最多走出两秒的路程。
        float speed = width * .61f;
        float left = start.X - Math.Max(area.Left, homeX - 2 * speed);
        float right = Math.Min(area.Right - width, homeX + 2 * speed) - start.X;
        bool goLeft = Math.Min(left, right) < speed ? left > right : Random.Shared.Next(2) == 0;
        float distance = Math.Min(goLeft ? left : right, speed * Random.Shared.Next(1, 3));
        if (distance < speed * .5f) return null;
        Vector2 end = new(start.X + (goLeft ? -distance : distance), start.Y);
        return new(start, end, now, distance / speed);
    }
}
