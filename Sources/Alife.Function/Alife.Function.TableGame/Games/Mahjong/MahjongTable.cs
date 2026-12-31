using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static Alife.Function.TableGame.Mahjong.MahjongHand;

namespace Alife.Function.TableGame.Mahjong;

public sealed class MahjongTable : GameTable
{
    public static MahjongTable Instance { get; } = new();

    public string Result => IsPlaying ? result : "";

    public string? Play(int index, string action)
    {
        lock (TableRooms.Gate)
        {
            if (TurnSeat == null)
                return "当前没有进行中的麻将对局。";
            if (IsPaused)
                return "对局已暂停。";
            if (index != Turn)
                return "还没轮到你行动。";

            string command = action.Trim();
            int choice = Choices.FindIndex(move => move.Label == command);
            if (choice < 0)
                return $"请选择当前合法行动之一：{Options}。";

            MahjongMove move = Choices[choice];
            Apply(move);
            if (result.Length > 0)
            {
                LastDiscard = null;
                LastAction = Winner is int winner ? $"{Winds[winner]}家{move.Kind}{Name(move.Tile)}" : "流局";
                NotifyAll($"【麻将终局】{result}。");
            }
            Commit();
            return null;
        }
    }

    protected override TableSeat? ActiveSeat => result.Length == 0 ? Seats[Turn] : null;
    protected override string StartNotice =>
        $"四人麻将开局，{string.Join("、", Seats.Select((seat, i) => $"{Winds[i]}家 {seat.Name}"))}。东家先打，请等待自己的回合提示。";
    protected override string StopNotice => "麻将对局已取消。";
    protected override string Rules => Guide + " 有胡先胡，留两面搭子和对子，先舍孤张字牌、幺九，勿泄露手牌。";

    internal const string Winds = "东南西北";
    internal const string Guide = "四人推倒胡，136 张无花，东家先打，四组顺子或刻杠加一对、门清七对（四张算两对）均可自摸或点炮胡。按座次截胡，可抢加杠，胡优先于碰和明杠，仅下家可吃，杠后补摸，末张打出只可胡，无人胡则流局。";

    internal MahjongHand[] Hands { get; private set; } = [];
    internal List<MahjongMove> Choices { get; private set; } = [];
    internal int Turn { get; private set; }
    internal int? Winner { get; private set; }
    internal int Remaining => tail - head;
    internal bool Drawn { get; private set; }
    internal string LastAction { get; private set; } = "";
    internal int? LastDiscard { get; private set; }
    internal int Source { get; private set; }

    readonly int[] wall = Enumerable.Range(0, 136).Select(i => i / 4).ToArray();
    readonly Queue<(int Seat, List<MahjongMove> Moves)> responses = new();
    int head;
    int tail;
    MahjongMove pending;
    string result = "";
    string Options => string.Join("、", Choices.Select(move => move.Label));

    protected override void OnStart()
    {
        Random.Shared.Shuffle(wall);
        head = 0;
        tail = wall.Length;
        responses.Clear();
        result = "";
        Winner = null;
        LastAction = "东家起手";
        LastDiscard = null;
        Hands = [new(), new(), new(), new()];
        foreach (MahjongHand hand in Hands)
        {
            hand.Tiles.AddRange(wall.AsSpan(head, 13));
            head += 13;
        }
        Draw(0);
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        lock (TableRooms.Gate)
        {
            int index = IndexOfSeat(seat);
            if (index != Turn || TurnSeat != seat)
                return "麻将回合已变更，请等待下一次提示。";

            StringBuilder text = new($"【麻将】你是{Winds[index]}家，余{Remaining}张。{LastAction}。");
            text.Append($"你的手牌：{string.Join(" ", Hands[index].Tiles.Select(Name))}");
            if (Drawn)
                text.Append($"（刚摸{Name(Hands[index].Tiles[^1])}）");
            for (int i = 0; i < Hands.Length; i++)
            {
                MahjongHand hand = Hands[i];
                text.Append($"\n{Winds[i]}家");
                foreach (MahjongMove meld in hand.Melds)
                    text.Append($" {meld.Describe(index == i)}");
                text.Append($" 牌河：{string.Join(" ", hand.River.Select(Name))}");
            }
            text.Append($"\n仅选一项：{Options}。格式 <MahjongMove>{Choices[0].Label}</MahjongMove>，等待新提示再行动。");
            return text.ToString();
        }
    }

    void Draw(int seat, bool supplement = false)
    {
        Turn = seat;
        Drawn = true;
        MahjongHand hand = Hands[Turn];
        hand.Tiles.Sort();
        int drawn = supplement ? wall[--tail] : wall[head++];
        hand.Tiles.Add(drawn);
        Choices = [];
        if (hand.WinningShape() != null)
            Choices.Add(new("自摸", drawn));
        if (Remaining > 0)
        {
            foreach (int tile in hand.Tiles.Distinct())
            {
                if (hand.Tiles.Count(value => value == tile) == 4)
                    Choices.Add(new("暗杠", tile));
                if (hand.Melds.Contains(new("碰", tile)))
                    Choices.Add(new("加杠", tile));
            }
        }
        OfferDiscards();
    }

    void OfferDiscards()
    {
        foreach (int tile in Hands[Turn].Tiles.Distinct())
            Choices.Add(new("打", tile));
    }

    void Apply(MahjongMove move)
    {
        MahjongHand hand = Hands[Turn];
        if (move.Kind == "过")
        {
            NextResponse();
            return;
        }

        if (move.Kind is "胡" or "自摸")
        {
            string method = "自摸";
            if (move.Kind == "胡")
            {
                TakeDiscard();
                hand.Tiles.Add(move.Tile);
                method = pending.Kind == "加杠" ? $"抢{Winds[Source]}家加杠胡" : $"胡牌（{Winds[Source]}家 {Seats[Source].Name} 点炮）";
            }
            Winner = Turn;
            result = $"{Winds[Turn]}家 {Seats[Turn].Name} {method} · {Name(move.Tile)} · {hand.WinningShape()}";
            return;
        }

        Drawn = false;
        LastAction = $"{Winds[Turn]}家{move.Describe(false)}";
        LastDiscard = null;
        if (move.Kind is "打" or "加杠")
        {
            Source = Turn;
            pending = move;
            hand.Tiles.Remove(move.Tile);
            hand.Tiles.Sort();
            if (move.Kind == "打")
            {
                hand.River.Add(move.Tile);
                LastDiscard = move.Tile;
            }
            OfferResponses(move.Tile);
            NextResponse();
            return;
        }

        responses.Clear();
        if (move.Kind != "暗杠")
        {
            TakeDiscard();
            hand.Tiles.Add(pending.Tile);
        }
        foreach (int tile in move.MeldTiles)
            hand.Tiles.Remove(tile);
        hand.Melds.Add(move);
        if (move.Kind is "暗杠" or "明杠")
        {
            Draw(Turn, true);
            return;
        }
        Choices = [];
        OfferDiscards();
    }

    void TakeDiscard()
    {
        if (pending.Kind == "打")
        {
            List<int> river = Hands[Source].River;
            river.RemoveAt(river.Count - 1);
            LastDiscard = null;
        }
    }

    void OfferResponses(int tile)
    {
        for (int distance = 1; distance <= 3; distance++)
        {
            int seat = (Source + distance) % 4;
            if (Hands[seat].WinningShape(tile) != null)
                responses.Enqueue((seat, [new("胡", tile)]));
        }
        if (pending.Kind == "加杠" || Remaining == 0)
            return;

        for (int distance = 1; distance <= 3; distance++)
        {
            int seat = (Source + distance) % 4;
            int copies = Hands[seat].Tiles.Count(value => value == tile);
            if (copies < 2)
                continue;
            List<MahjongMove> moves = [new("碰", tile)];
            if (copies == 3)
                moves.Add(new("明杠", tile));
            responses.Enqueue((seat, moves));
        }

        if (tile >= 27)
            return;
        int next = (Source + 1) % 4;
        List<MahjongMove> sequences = [];
        for (int start = tile - 2; start <= tile; start++)
        {
            if (start < 0 || start / 9 != tile / 9 || start % 9 > 6)
                continue;
            MahjongMove sequence = new("吃", start);
            if (sequence.MeldTiles.All(value => value == tile || Hands[next].Tiles.Contains(value)))
                sequences.Add(sequence);
        }
        if (sequences.Count > 0)
            responses.Enqueue((next, sequences));
    }

    void NextResponse()
    {
        if (responses.Count > 0)
        {
            (Turn, Choices) = responses.Dequeue();
            Choices.Add(new("过", pending.Tile));
            return;
        }
        if (pending.Kind == "加杠")
        {
            List<MahjongMove> melds = Hands[Source].Melds;
            melds[melds.IndexOf(new("碰", pending.Tile))] = pending;
            Draw(Source, true);
        }
        else if (Remaining == 0)
            result = "牌墙摸完，无人胡牌，流局";
        else
            Draw((Source + 1) % 4);
    }
}
