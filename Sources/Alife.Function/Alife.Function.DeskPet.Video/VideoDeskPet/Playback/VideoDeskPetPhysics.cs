using System;
using System.Drawing;
using System.Numerics;

namespace Alife.Function.DeskPet;

/// <summary>Native logical-pixel physics. No renderer/dispatcher or animation-frame dependence.</summary>
internal sealed class VideoDeskPetPhysics
{
    const float AirDrag = 2.25f, MaxThrowSpeed = 2450, MinThrowSpeed = 360;
    const float FastThrowSpeed = 1200, FallSpeed = 80;
    const float EdgeBounce = .68f;
    const float TurnDistance = 12;
    const float SettleSpeed = 16, ImpactSpeed = 260;

    readonly RectangleF body;
    readonly Func<string, bool> hasAnimation;
    RectangleF area;
    Vector2 velocity, startPointer, previousPointer;
    float launchSpeed;
    float holdSeconds, shakeClock, reversalTime, shakingUntil, swayRange, handMotion, steadyMotion;
    int reversals;
    Vector2 lastSample, previousStroke, turnStart, farthest;
    bool moveStarted;

    public Vector2 Position { get; private set; }
    public string State { get; private set; } = "idle";
    public bool IsGrabbed { get; private set; }
    public bool ShakeDizzyTriggered { get; private set; }
    public bool IsResting => State == "idle";
    public bool IsTapCandidate => State == "armed" && !moveStarted;
    public Vector2 Velocity => velocity;
    public string? ThrowReaction { get; private set; }
    public bool FacingLeft { get; private set; }
    public float Sway { get; private set; }
    public int SwayDirection => Math.Abs(Sway) >= .18f ? Math.Sign(Sway) : 0;

    public VideoDeskPetPhysics(RectangleF area, RectangleF body, Vector2 start, Func<string, bool> hasAnimation)
    {
        this.area = area;
        this.body = body;
        this.hasAnimation = hasAnimation;
        Position = ClampPosition(start);
    }

    public void SetArea(RectangleF value)
    {
        area = value;
        Position = ClampPosition(Position);
    }

    public void SetPosition(Vector2 position)
    {
        if (IsResting == false) return;
        Vector2 next = ClampPosition(position);
        if (next.X != Position.X) FacingLeft = next.X < Position.X;
        Position = next;
    }

    public (Vector2 Position, bool Mirrored)? PlanContact(PointF target, Vector2 contact, Size size, Func<PointF, bool>? canStand = null)
    {
        if (area.Contains(target) == false) return null;
        Vector2 normal = new(target.X - contact.X, target.Y - contact.Y);
        Vector2 mirrored = new(target.X - (size.Width - contact.X), normal.Y);
        bool flip = Vector2.DistanceSquared(Position, mirrored) < Vector2.DistanceSquared(Position, normal);
        Vector2 nearest = flip ? mirrored : normal, other = flip ? normal : mirrored;
        if (Fits(nearest)) return (nearest, flip);
        return Fits(other) ? (other, !flip) : null;

        // 站位一经裁边，视频里的接触点就会偏离目标。
        bool Fits(Vector2 origin) => ClampPosition(origin) == origin &&
            (canStand == null || canStand(new(origin.X + size.Width / 2f, origin.Y + size.Height / 2f)));
    }

    public bool Grab(Vector2 pointer)
    {
        if (IsGrabbed) return false;
        IsGrabbed = true;
        startPointer = previousPointer = pointer;
        // Only the part hanging below the hand is free to swing.
        swayRange = Math.Clamp((body.Bottom - (pointer.Y - Position.Y)) / body.Height, 0, 1);
        velocity = Vector2.Zero;
        moveStarted = false;
        Sway = handMotion = steadyMotion = shakeClock = reversalTime = shakingUntil = 0;
        reversals = 0;
        lastSample = turnStart = farthest = pointer;
        previousStroke = Vector2.Zero;
        Start("armed");
        return true;
    }

    public bool Drag(Vector2 pointer, float dt)
    {
        ShakeDizzyTriggered = false;
        if (IsGrabbed == false) return false;
        bool newDrag = moveStarted == false && Vector2.DistanceSquared(pointer, startPointer) >= 16;
        moveStarted |= newDrag;
        holdSeconds += dt;
        if (State == "armed" && (moveStarted || holdSeconds >= .125f))
            Start("grabbed");
        if (moveStarted == false) return false;
        shakeClock += dt;
        if (shakeClock - reversalTime > .30f)
        {
            reversals = 0;
            reversalTime = shakeClock;
            turnStart = farthest = previousPointer;
        }
        Vector2 stroke = pointer - lastSample;
        if (stroke.LengthSquared() >= TurnDistance * TurnDistance)
        {
            if (Vector2.Dot(previousStroke, stroke) < 0 && reversals == 0 && State != "dizzy") newDrag = true;
            previousStroke = stroke;
            lastSample = pointer;
        }
        if (HasReversed(pointer))
        {
            reversals++;
            reversalTime = shakeClock;
            ShakeDizzyTriggered = reversals == 5 && State != "dizzy";
            if (ShakeDizzyTriggered && hasAnimation("dizzy")) Start("dizzy");
            if (reversals >= 3 && State != "dizzy")
            {
                shakingUntil = shakeClock + .34f;
                if (State != "shake") Start("shake");
            }
        }
        if (State == "shake" && shakeClock >= shakingUntil) Start("grabbed");
        // Discard only the displacement blocked by a screen edge. Never snap the cursor to the head.
        Vector2 next = ClampPosition(Position + (pointer - previousPointer));
        previousPointer = pointer;
        // Lag behind a change of speed, then return to the animated hold during a steady drag.
        float decay = MathF.Exp(-dt / .085f);
        float motion = (Position.X - next.X) / (body.Width * 10 * dt);
        // Pointer reports and the window timer can alternate. Smooth before measuring acceleration.
        handMotion = Math.Clamp(handMotion * decay + motion * (1 - decay), -1, 1);
        float deflection = handMotion - steadyMotion;
        Sway = handMotion * deflection > 0 ? Math.Clamp(deflection, -1, 1) * swayRange : 0;
        steadyMotion += (handMotion - steadyMotion) * (1 - MathF.Exp(-dt / .18f));
        Position = next;
        return newDrag;
    }

    public void Release(Vector2 sampledVelocity, bool cancelled)
    {
        IsGrabbed = false;
        if (State == "dizzy") return;
        float speed = sampledVelocity.Length();
        if (moveStarted == false || cancelled || float.IsFinite(speed) == false || speed < MinThrowSpeed)
        {
            Start("idle");
            return;
        }
        launchSpeed = Math.Min(speed, MaxThrowSpeed);
        velocity = sampledVelocity * (launchSpeed / speed);
        FacingLeft = velocity.X < 0;
        Start("airborne");
    }

    public void FinishThrowReaction()
    {
        if (State is not ("dizzy" or "fall")) return;
        velocity = Vector2.Zero;
        Start(IsGrabbed ? "grabbed" : "idle");
    }

    public void Step(float delta)
    {
        ThrowReaction = null;
        if (velocity == Vector2.Zero || float.IsFinite(delta) == false || delta <= 0) return;
        float total = Math.Min(delta, .05f);
        for (float left = total; left > 0;)
        {
            float step = Math.Min(left, 1f / 120);
            left -= step;
            Integrate(step);
        }
    }

    bool HasReversed(Vector2 pointer)
    {
        // 手腕转弯常走弧线，沿本段去程方向累计回退距离，避免相邻采样点的夹角漏判。
        Vector2 outward = farthest - turnStart;
        float distanceSquared = outward.LengthSquared();
        if (distanceSquared >= TurnDistance * TurnDistance &&
            Vector2.Dot(farthest - pointer, outward) >= TurnDistance * MathF.Sqrt(distanceSquared))
        {
            turnStart = farthest;
            farthest = pointer;
            return true;
        }
        if (Vector2.DistanceSquared(pointer, turnStart) > distanceSquared) farthest = pointer;
        return false;
    }

    void Integrate(float dt)
    {
        float decay = MathF.Exp(-AirDrag * dt);
        float travelFactor = (1 - decay) / AirDrag;
        float minX = area.Left - body.Left, minY = area.Top - body.Top;
        bool hit = false;
        Position = new(
            AdvanceAxis(Position.X, ref velocity.X, minX, Math.Max(minX, area.Right - body.Right), travelFactor, decay, ref hit),
            AdvanceAxis(Position.Y, ref velocity.Y, minY, Math.Max(minY, area.Bottom - body.Bottom), travelFactor, decay, ref hit));
        if (State == "airborne")
        {
            FacingLeft = velocity.X < 0;
            if (hit && launchSpeed > 0)
                React("dizzy");
            else if (launchSpeed >= FastThrowSpeed && velocity.LengthSquared() <= FallSpeed * FallSpeed)
                React("fall");
        }
        if (velocity.LengthSquared() < SettleSpeed * SettleSpeed)
        {
            velocity = Vector2.Zero;
            if (State == "airborne") Start("idle");
        }
    }

    void React(string reaction)
    {
        // 同一趟甩飞只结算一次，即使角色包没有对应视频。
        launchSpeed = 0;
        ThrowReaction = reaction;
        if (hasAnimation(reaction) == false) return;
        Start(reaction);
    }

    static float AdvanceAxis(float position, ref float speed, float min, float max,
        float travelFactor, float decay, ref bool hit)
    {
        if (min >= max) { speed = 0; return min; }
        float startSpeed = speed;
        float target = position + startSpeed * travelFactor;
        speed = startSpeed * decay;
        float edge = Math.Clamp(target, min, max);
        if (edge == target) return target;

        // Exponential drag implies |v_at_impact| = |v_start| - k * distance.
        // Reflect the unspent travel rather than holding the sprite against the wall for a tick.
        float speedAtImpact = Math.Abs(startSpeed) - AirDrag * Math.Abs(edge - position);
        hit |= speedAtImpact >= ImpactSpeed;
        speed *= -EdgeBounce;
        return Math.Clamp(edge - (target - edge) * EdgeBounce, min, max);
    }

    public Vector2 ClampPosition(Vector2 point)
    {
        float minX = area.Left - body.Left, minY = area.Top - body.Top;
        return new(Math.Clamp(point.X, minX, Math.Max(minX, area.Right - body.Right)),
                   Math.Clamp(point.Y, minY, Math.Max(minY, area.Bottom - body.Bottom)));
    }

    void Start(string next)
    {
        if (next == "dizzy") FacingLeft = false;
        State = next;
        holdSeconds = 0;
    }
}

