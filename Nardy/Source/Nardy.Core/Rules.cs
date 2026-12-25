namespace Nardy.Core;

public interface IRules
{
    IReadOnlyList<Move> LegalMoves(Position position);
}

// Сначала строим все варианты одного шага, затем отбрасываем те, где
// продолжение заведомо использует меньше костей, чем возможно.
public abstract class Rules : IRules
{
    public static Rules For(Variant variant) => variant == Variant.Short ? Short : Long;
    private static readonly ShortRules Short = new();
    private static readonly LongRules Long = new();

    public IReadOnlyList<Move> LegalMoves(Position p)
    {
        var choices = Steps(p).Select(m => (Move: m, Used: 1 + Depth(After(p, m)))).ToList();
        if (choices.Count == 0) return [];
        int max = choices.Max(x => x.Used);
        int high = max == 1 ? choices.Max(x => x.Move.Die) : 0;
        return choices.Where(x => x.Used == max && x.Move.Die >= high).Select(x => x.Move).ToArray();
    }

    private int Depth(Position p)
    {
        int result = 0;
        foreach (var move in Steps(p))
        {
            result = Math.Max(result, 1 + Depth(After(p, move)));
            if (result == p.Dice.Length) break;
        }
        return result;
    }

    private IEnumerable<Move> Steps(Position p)
    {
        if (p.Winner != null || p.Dice.Length == 0) yield break;
        bool onBar = p.Bar[(int)p.Turn] > 0;
        int first = onBar ? -1 : Enumerable.Range(0, 24).First(i => p.Board[p.Point(i)] * p.Sign > 0);
        foreach (int d in p.Dice.Distinct())
        {
            for (int step = first; step < (onBar ? 0 : 24); step++)
            {
                int from = onBar ? Move.Bar : p.Point(step);
                if (!onBar && p.Board[from] * p.Sign <= 0) continue;
                if (step == 0 && !CanLeaveHead(p)) continue;
                int next = step + d;
                if (next >= 24)
                {
                    if (first >= 18 && (next == 24 || first == step)) yield return new(from, Move.Off, d);
                    continue;
                }
                var move = new Move(from, p.Point(next), d);
                if (CanLand(p, move)) yield return move;
            }
        }
    }

    protected virtual bool CanLeaveHead(Position p) => true;
    protected abstract bool CanLand(Position p, Move move);

    internal static Position After(Position p, Move move)
    {
        var board = (int[])p.Board.Clone();
        int[] bar = [.. p.Bar], off = [.. p.Off];
        int side = (int)p.Turn, sign = p.Sign;
        if (move.From == Move.Bar) bar[side]--;
        else board[move.From] -= sign;
        if (move.To == Move.Off) off[side]++;
        else
        {
            if (board[move.To] == -sign)
            {
                board[move.To] = 0;
                bar[1 - side]++;
            }
            board[move.To] += sign;
        }
        var dice = p.Dice.ToList();
        dice.Remove(move.Die);
        int head = p.Variant == Variant.Long && move.From == p.Point(0) ? 1 : 0;
        return p with { Board = board, Bar = bar, Off = off, Dice = [.. dice], FromHead = p.FromHead + head };
    }
}

public sealed class ShortRules : Rules
{
    protected override bool CanLand(Position p, Move move) => p.Board[move.To] * p.Sign >= -1;
}

public sealed class LongRules : Rules
{
    protected override bool CanLeaveHead(Position p)
    {
        bool doubleStart = p.TurnNumber <= 2 && p.Roll is [3, 3] or [4, 4] or [6, 6];
        return p.FromHead < (doubleStart ? 2 : 1);
    }

    protected override bool CanLand(Position p, Move move)
    {
        if (p.Board[move.To] * p.Sign < 0) return false;
        if (p.Board[move.To] != 0 || p.Off[1 - (int)p.Turn] > 0) return true;
        // Проверяем все шестёрки с новой шашкой вдоль пути соперника.
        var other = p.Turn == Side.White ? Side.Black : Side.White;
        int destination = p.Progress(move.To, other);
        int run = 0, lastWall = -1, front = -1;
        for (int i = 0; i < 24; i++)
        {
            int idx = (p.Point(i) + 12) % 24;
            int n = p.Board[idx] * p.Sign + (idx == move.To ? 1 : 0) - (idx == move.From ? 1 : 0);
            if (n < 0) front = i;
            run = n > 0 ? run + 1 : 0;
            if (run >= 6 && i >= destination && i - 5 <= destination) lastWall = i;
        }
        return lastWall < 0 || front > lastWall;
    }
}
