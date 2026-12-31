using System;
using System.Collections.Generic;

namespace Alife.Function.TableGame.Reversi;

sealed class ReversiBoard
{
    public static ReversiBoard Opening { get; } = new();

    public static string Coordinate(int square) => $"{(char)('a' + square % 8)}{square / 8 + 1}";

    public char this[int square] => cells[square];
    public char Turn { get; }
    public int BlackCount { get; }
    public int WhiteCount { get; }
    public int LastMove { get; } = -1;
    public IReadOnlyList<int> Flipped { get; } = [];
    public bool Passed { get; }
    public bool IsOver => moves.Count == 0;
    public IReadOnlyDictionary<int, List<int>> Moves => moves;

    public ReversiBoard Play(int square) => new(this, square);

    readonly char[] cells;
    readonly Dictionary<int, List<int>> moves = [];

    ReversiBoard()
    {
        cells = new char[64];
        Array.Fill(cells, '.');
        cells[27] = cells[36] = 'W';
        cells[28] = cells[35] = 'B';
        BlackCount = WhiteCount = 2;
        Turn = 'B';
        FindMoves();
    }

    ReversiBoard(ReversiBoard previous, int square)
    {
        LastMove = square;
        Flipped = previous.moves[square];
        cells = (char[])previous.cells.Clone();
        cells[square] = previous.Turn;
        foreach (int flipped in Flipped)
            cells[flipped] = previous.Turn;

        BlackCount = cells.AsSpan().Count('B');
        WhiteCount = cells.AsSpan().Count('W');
        Turn = previous.Turn == 'B' ? 'W' : 'B';
        FindMoves();
        if (moves.Count > 0)
            return;

        Turn = previous.Turn;
        FindMoves();
        Passed = moves.Count > 0;
    }

    void FindMoves()
    {
        char opponent = Turn == 'B' ? 'W' : 'B';
        for (int square = 0; square < cells.Length; square++)
        {
            if (cells[square] != '.')
                continue;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0)
                    continue;
                int x = square % 8 + dx;
                int y = square / 8 + dy;
                int length = 0;
                while (x is >= 0 and < 8 && y is >= 0 and < 8 && cells[y * 8 + x] == opponent)
                {
                    length++;
                    x += dx;
                    y += dy;
                }
                if (length == 0 || x is < 0 or >= 8 || y is < 0 or >= 8 || cells[y * 8 + x] != Turn)
                    continue;

                if (moves.TryGetValue(square, out List<int>? flips) == false)
                    moves.Add(square, flips = []);
                for (int i = 1; i <= length; i++)
                    flips.Add(square + i * (dy * 8 + dx));
            }
        }
    }
}
