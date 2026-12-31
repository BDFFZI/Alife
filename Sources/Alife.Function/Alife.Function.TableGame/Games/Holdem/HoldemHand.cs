using System;
using System.Linq;

namespace Alife.Function.TableGame.Holdem;

readonly record struct Card(int Rank, char Suit)
{
    public string Label => Rank <= 10 ? Rank.ToString() : "JQKA"[Rank - 11].ToString();
    public override string ToString() => $"{Suit}{Label}";
}

static class HoldemHand
{
    public static string Name(int score) => Names[score >> 20];

    public static int Evaluate(Card[] cards)
    {
        int[] ranks = cards.Select(card => card.Rank).OrderDescending().ToArray();
        int[] flush = cards.GroupBy(card => card.Suit).Where(group => group.Count() >= 5)
            .SelectMany(group => group.Select(card => card.Rank)).OrderDescending().ToArray();
        int straightFlush = StraightHigh(flush);
        if (straightFlush > 0)
            return Score(8, straightFlush);

        IGrouping<int, int>[] groups = ranks.GroupBy(rank => rank)
            .OrderByDescending(group => group.Count()).ToArray();
        int high = groups[0].Key;
        if (groups[0].Count() == 4)
            return Score(7, high, ranks.First(rank => rank != high));
        if (groups[0].Count() == 3 && groups[1].Count() >= 2)
            return Score(6, high, groups[1].Key);
        if (flush.Length > 0)
            return Score(5, flush.AsSpan(0, 5));
        int straight = StraightHigh(ranks);
        if (straight > 0)
            return Score(4, straight);
        if (groups[0].Count() == 3)
            return Score(3, high, groups[1].Key, groups[2].Key);
        if (groups[1].Count() == 2)
        {
            int low = groups[1].Key;
            return Score(2, high, low, ranks.First(rank => rank != high && rank != low));
        }
        if (groups[0].Count() == 2)
            return Score(1, high, groups[1].Key, groups[2].Key, groups[3].Key);
        return Score(0, ranks.AsSpan(0, 5));
    }

    static readonly string[] Names = ["高牌", "一对", "两对", "三条", "顺子", "同花", "葫芦", "四条", "同花顺"];

    static int StraightHigh(int[] ranks)
    {
        int previous = 0;
        int run = 0;
        foreach (int rank in ranks)
        {
            if (previous == rank)
                continue;
            run = previous == rank + 1 ? run + 1 : 1;
            if (run == 5)
                return rank + 4;
            previous = rank;
        }
        return run == 4 && previous == 2 && ranks[0] == 14 ? 5 : 0;
    }

    // 牌型在高位，其后五个点数按比牌顺序各占四位，花色不参与比较。
    static int Score(int category, params ReadOnlySpan<int> ranks)
    {
        int score = category << 20;
        for (int i = 0; i < ranks.Length; i++)
            score |= ranks[i] << (16 - i * 4);
        return score;
    }
}
