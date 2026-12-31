using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;

namespace Alife.Function.DeskPet;

internal sealed record MoveRequest(Vector2 Start, Vector2 End, long Started, double Duration, TaskCompletionSource? Done = null)
{
    public bool FacesLeft => End.X < Start.X;

    public bool Advance(VideoDeskPetPhysics pet, long now)
    {
        double progress = Math.Clamp(Stopwatch.GetElapsedTime(Started, now).TotalSeconds / Duration, 0, 1);
        pet.SetPosition(Vector2.Lerp(Start, End, (float)progress));
        return progress >= 1;
    }
}

internal sealed class MovementModule
{
    public MoveRequest? Current { get; private set; }

    public Task WalkTo(VideoDeskPetPhysics pet, Vector2 target, int width)
    {
        float distance = Vector2.Distance(pet.Position, target);
        if (distance < 1 || pet.IsResting == false) return Task.CompletedTask;
        return Start(pet.Position, target, Math.Clamp(distance / (width * .9), .15, 5));
    }

    public Task Start(Vector2 start, Vector2 end, double seconds)
    {
        End();
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Current = new(start, end, Stopwatch.GetTimestamp(), seconds, done);
        return done.Task;
    }

    public void End()
    {
        Current?.Done?.TrySetResult();
        Current = null;
    }
}
