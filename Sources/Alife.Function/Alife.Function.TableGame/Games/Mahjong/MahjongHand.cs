using System;
using System.Collections.Generic;

namespace Alife.Function.TableGame.Mahjong;

sealed class MahjongHand
{
    // 万、筒、条各占连续九个编号，随后是东南西北中发白。
    public static string Name(int tile) => tile < 27 ? $"{tile % 9 + 1}{"万筒条"[tile / 9]}" : "东南西北中发白"[tile - 27].ToString();

    public List<int> Tiles { get; } = [];
    public List<int> River { get; } = [];
    public List<MahjongMove> Melds { get; } = [];

    public string? WinningShape(int? extra = null)
    {
        Span<int> counts = stackalloc int[34];
        counts.Clear();
        foreach (int tile in Tiles)
            counts[tile]++;
        if (extra is int incoming)
            counts[incoming]++;

        if (Melds.Count == 0 && counts.ContainsAny(1, 3) == false)
            return "七对";

        for (int pair = 0; pair < counts.Length; pair++)
        {
            if (counts[pair] < 2)
                continue;
            counts[pair] -= 2;
            if (CanGroup(counts, 0))
                return "普通胡";
            counts[pair] += 2;
        }
        return null;
    }

    static bool CanGroup(Span<int> counts, int first)
    {
        while (first < counts.Length && counts[first] == 0)
            first++;
        if (first == counts.Length)
            return true;

        if (counts[first] >= 3)
        {
            counts[first] -= 3;
            if (CanGroup(counts, first))
                return true;
            counts[first] += 3;
        }
        if (first >= 27 || first % 9 > 6 || counts[first + 1] == 0 || counts[first + 2] == 0)
            return false;

        counts[first]--;
        counts[first + 1]--;
        counts[first + 2]--;
        if (CanGroup(counts, first))
            return true;
        counts[first]++;
        counts[first + 1]++;
        counts[first + 2]++;
        return false;
    }
}

readonly record struct MahjongMove(string Kind, int Tile)
{
    public string Label => Kind switch
    {
        "吃" => $"吃{Tile % 9 + 1}{Tile % 9 + 2}{MahjongHand.Name(Tile + 2)}",
        "打" or "加杠" or "暗杠" => Kind + MahjongHand.Name(Tile),
        _ => Kind
    };

    public int[] MeldTiles => Kind switch
    {
        "吃" => [Tile, Tile + 1, Tile + 2],
        "碰" => [Tile, Tile, Tile],
        _ => [Tile, Tile, Tile, Tile]
    };

    public string Describe(bool owner) => Kind switch
    {
        "吃" => Label,
        "暗杠" when owner == false => Kind,
        _ => Kind + MahjongHand.Name(Tile)
    };
}
