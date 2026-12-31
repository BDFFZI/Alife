using System;
using System.Collections.Generic;
using System.Linq;

namespace Alife.Function.TableGame.Chess;

readonly record struct ChessMove(int From, int To, char Promotion = default)
{
    public static string Coordinate(int square) => $"{(char)('a' + square % 8)}{1 + square / 8}";

    public override string ToString() => Coordinate(From) + Coordinate(To) + (Promotion == default ? "" : Promotion.ToString());
}

sealed class ChessPosition(string board, bool white, string castling, int enPassant, int halfMoves)
{
    public static ChessPosition Initial { get; } = new(
        "RNBQKBNRPPPPPPPP................................pppppppprnbqkbnr", true, "KQkq", -1, 0);

    public string Board => board;
    public bool White => white;
    public int HalfMoves => halfMoves;
    public int CheckedKing => IsAttacked(board.IndexOf(Own('K')), white) ? board.IndexOf(Own('K')) : -1;

    public (string, bool, string, int) RepetitionKey(List<ChessMove> legal)
    {
        // 只有能合法吃过路兵时，过路格才影响重复局面。
        bool canCapture = enPassant >= 0 && legal.Any(move => move.To == enPassant && board[move.From] == Own('P'));
        return (board, white, castling, canCapture ? enPassant : -1);
    }

    public bool HasInsufficientMaterial()
    {
        int knights = 0;
        int bishopColor = -1;
        for (int square = 0; square < 64; square++)
        {
            switch (char.ToUpperInvariant(board[square]))
            {
                case 'P' or 'Q' or 'R': return false;
                case 'N': knights++; break;
                case 'B':
                    int color = (square % 8 + square / 8) % 2;
                    if (bishopColor >= 0 && color != bishopColor)
                        return false;
                    bishopColor = color;
                    break;
            }
        }
        return knights == 0 || knights == 1 && bishopColor < 0;
    }

    public List<ChessMove> LegalMoves()
    {
        List<ChessMove> moves = [];
        int king = board.IndexOf(Own('K'));
        for (int from = 0; from < 64; from++)
        {
            if (IsOwn(board[from]) == false)
                continue;

            char piece = char.ToUpperInvariant(board[from]);
            if (piece == 'P')
            {
                int step = white ? 8 : -8;
                if (board[from + step] == '.')
                {
                    AddPawn(from + step);
                    if (from / 8 == (white ? 1 : 6) && board[from + step * 2] == '.')
                        Add(new(from, from + step * 2));
                }
                CapturePawn(step - 1);
                CapturePawn(step + 1);
                continue;
            }

            if (piece == 'K' && castling.Length != 0 && IsAttacked(from, white) == false)
            {
                Castle(1, 'K');
                Castle(-1, 'Q');
            }
            ReadOnlySpan<int> directions = piece switch
            {
                'R' => Straight,
                'B' => Diagonal,
                'N' => Jumps,
                _ => AllDirections
            };
            foreach (int step in directions)
            {
                for (int to = Next(from, step); to >= 0 && IsOwn(board[to]) == false; to = Next(to, step))
                {
                    Add(new(from, to));
                    if (board[to] != '.' || piece is 'K' or 'N')
                        break;
                }
            }

            void CapturePawn(int step)
            {
                int to = Next(from, step);
                if (to >= 0 && (to == enPassant || board[to] != '.' && IsOwn(board[to]) == false))
                    AddPawn(to);
            }

            void AddPawn(int to)
            {
                if (to / 8 is 0 or 7)
                {
                    foreach (char choice in "qrbn")
                        Add(new(from, to, choice));
                }
                else
                    Add(new(from, to));
            }

            void Castle(int step, char right)
            {
                if (castling.Contains(Own(right)) == false || board[from + step] != '.' || board[from + step * 2] != '.')
                    return;
                if (step < 0 && board[from - 3] != '.')
                    return;
                if (IsAttacked(from + step, white) == false)
                    Add(new(from, from + step * 2));
            }
        }
        return moves;

        void Add(ChessMove move)
        {
            ChessPosition next = Play(move);
            if (next.IsAttacked(move.From == king ? move.To : king, white) == false)
                moves.Add(move);
        }
    }

    public ChessPosition Play(ChessMove move)
    {
        (int from, int to, char promotion) = move;
        char piece = board[from];
        bool pawn = piece == Own('P');
        Span<char> next = stackalloc char[64];
        board.CopyTo(next);
        next[from] = '.';
        next[to] = promotion == default ? piece : Own(promotion);
        if (pawn && to == enPassant)
            next[to + (white ? -8 : 8)] = '.';
        if (piece == Own('K') && Math.Abs(to - from) == 2)
        {
            next[from + (to > from ? 3 : -4)] = '.';
            next[(from + to) / 2] = Own('R');
        }

        string rights = RemoveRights(RemoveRights(castling, from), to);
        int target = pawn && Math.Abs(to - from) == 16 ? (from + to) / 2 : -1;
        return new(new string(next), !white, rights, target, pawn || board[to] != '.' ? 0 : halfMoves + 1);
    }

    static readonly int[] Straight = [1, -1, 8, -8];
    static readonly int[] Diagonal = [7, -7, 9, -9];
    static readonly int[] AllDirections = [.. Straight, .. Diagonal];
    static readonly int[] Jumps = [6, -6, 10, -10, 15, -15, 17, -17];

    static string RemoveRights(string rights, int square) => square switch
    {
        0 => rights.Replace("Q", ""),
        7 => rights.Replace("K", ""),
        4 => rights.Replace("K", "").Replace("Q", ""),
        56 => rights.Replace("q", ""),
        63 => rights.Replace("k", ""),
        60 => rights.Replace("k", "").Replace("q", ""),
        _ => rights
    };

    static int Next(int square, int step)
    {
        int to = square + step;
        return to is >= 0 and < 64 && Math.Abs(to % 8 - square % 8) <= 2 ? to : -1;
    }

    char Own(char piece) => white ? char.ToUpperInvariant(piece) : char.ToLowerInvariant(piece);
    bool IsOwn(char piece) => piece != '.' && char.IsUpper(piece) == white;

    bool IsAttacked(int square, bool byBlack)
    {
        foreach (int step in Jumps)
        {
            int to = Next(square, step);
            if (to >= 0 && board[to] == (byBlack ? 'n' : 'N'))
                return true;
        }
        foreach (int step in AllDirections)
        {
            bool diagonal = Math.Abs(step) is 7 or 9;
            for (int to = Next(square, step); to >= 0; to = Next(to, step))
            {
                char piece = board[to];
                if (piece == '.')
                    continue;
                if (char.IsLower(piece) != byBlack)
                    break;
                char kind = char.ToUpperInvariant(piece);
                if (kind == 'Q' || kind == (diagonal ? 'B' : 'R'))
                    return true;
                if (to == square + step && (kind == 'K' || kind == 'P' && diagonal && (step > 0) == byBlack))
                    return true;
                break;
            }
        }
        return false;
    }
}
