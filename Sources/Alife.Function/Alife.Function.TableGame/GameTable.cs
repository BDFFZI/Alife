using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;

namespace Alife.Function.TableGame;

public class TableSeat
{
    public required string Name { get; init; }
    public Character? Character { get; init; }
    public ChatBot? ChatBot { get; init; }
    public bool IsBriefed { get; set; }

    public bool IsHuman => ChatBot == null;
}

/// <summary>
/// 牌桌基类：管理座位，并在轮到 AI 座位时驱动其对话。
/// 派生类只负责规则与局面描述；每次状态变化都通过 <see cref="Commit"/> 通知牌桌。
/// </summary>
public abstract class GameTable
{
    const int MaxAiAttempts = 3;

    public event Action? Changed;

    public IReadOnlyList<TableSeat> Seats => seats;
    public bool IsPlaying => seats.Length > 0;
    public bool IsPaused { get; private set; }
    public TableSeat? TurnSeat => IsPlaying ? ActiveSeat : null;
    public int HumanIndex => Array.FindIndex(seats, seat => seat.IsHuman);

    public void Start(IReadOnlyList<TableSeat> players)
    {
        lock (TableRooms.Gate)
        {
            if (TurnSeat != null)
                return;
            TableRooms.OnManualStart(this, players);
            StartRoom(players.ToArray());
        }
    }
    public void Stop() => Stop(null);
    internal void Stop(ChatBot? departing)
    {
        lock (TableRooms.Gate)
        {
            TableSeat[] activePlayers = TurnSeat == null ? [] : seats;
            seats = [];
            IsPaused = false;
            Notify(activePlayers, StopNotice, activePlayers.FirstOrDefault(seat => seat.ChatBot == departing));
            Commit();
        }
    }
    public void Resume()
    {
        IsPaused = false;
        Commit();
    }
    public int IndexOfCharacter(Character character)
    {
        return Array.FindIndex(seats, seat => seat.Character == character);
    }

    internal string? TryStart(IReadOnlyList<TableSeat> players)
    {
        lock (TableRooms.Gate)
        {
            if (IsPlaying || TableRooms.Reserved(this, players))
                return "已有对局或房间，请先结束对局或退出等待房。";
            StartRoom(players.ToArray());
            return null;
        }
    }
    internal void StartRoom(TableSeat[] players, string? roomName = null)
    {
        seats = players;
        IsPaused = false;
        foreach (TableSeat seat in seats)
            seat.IsBriefed = false;

        OnStart();
        string notice = roomName == null ? StartNotice : $"[桌游] 「{roomName}」已满员。{StartNotice}";
        TableSeat? first = TurnSeat;
        // 先手 AI 一次接收开局和局面，避免两个请求互相打断。
        openingNotice = first is { IsHuman: false } ? notice : null;
        Notify(seats, notice, first);
        Commit();
    }

    protected abstract TableSeat? ActiveSeat { get; }
    protected abstract string Rules { get; }
    protected abstract string StartNotice { get; }
    protected abstract string StopNotice { get; }
    protected abstract void OnStart();
    protected abstract string DescribeTurn(TableSeat seat);

    protected int IndexOfSeat(TableSeat seat)
    {
        return Array.IndexOf(seats, seat);
    }
    protected void Commit()
    {
        version++;
        if (TurnSeat == null)
            TableRooms.OnFinished(this);
        Changed?.Invoke();
        Kick();
    }
    protected void NotifyAll(string message)
    {
        Notify(seats, message);
    }

    static void Notify(TableSeat[] players, string message, TableSeat? except = null)
    {
        foreach (TableSeat seat in players)
        {
            if (seat != except)
                seat.ChatBot?.Poke(message);
        }
    }

    void Kick()
    {
        lock (driveLock)
        {
            if (driving)
                return;
            driving = true;
        }

        _ = DriveAsync();
    }
    async Task DriveAsync()
    {
        while (true)
        {
            TableSeat? seat;
            lock (driveLock)
            {
                seat = IsPlaying && IsPaused == false ? ActiveSeat : null;
                if (seat == null || seat.IsHuman)
                {
                    driving = false;
                    return;
                }
            }

            bool acted = false;
            for (int attempt = 0; attempt < MaxAiAttempts && acted == false && TurnSeat == seat; attempt++)
            {
                int beforeVersion = version;
                await AskAsync(seat);
                acted = version != beforeVersion;
            }

            if (acted == false && TurnSeat == seat)
            {
                IsPaused = true;
                Changed?.Invoke();
            }
        }
    }
    async Task AskAsync(TableSeat seat)
    {
        string message = seat.IsBriefed ? "" : Rules + "\n\n";
        if (openingNotice != null)
        {
            message = $"{ChatBot.PokeMessageTag}\n{openingNotice}\n\n{message}";
            openingNotice = null;
        }
        try
        {
            using OccupationMarker thinkingMarker = seat.ChatBot!.LanguageModel!.GetThinkingRequester().Rent($"{seat.Name}正在进行对局");
            await seat.ChatBot!.ChatAsync(message + DescribeTurn(seat));
        }
        catch (Exception exception)
        {
            AlifeLog.LogError(exception);
        }
        seat.IsBriefed = true;
    }

    TableSeat[] seats = [];
    string? openingNotice;
    int version;
    bool driving;
    readonly object driveLock = new();
}
