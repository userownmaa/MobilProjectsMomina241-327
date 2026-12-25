using System.Text.Json.Serialization;

namespace Nardy.Core;

public enum Variant { Short, Long }
public enum Opponent { Local, Bot }
public enum Side { White, Black }

public readonly record struct Move(int From, int To, int Die)
{
    public const int Bar = -1, Off = 24;
    public override string ToString() =>
        $"{(From == Bar ? "бар" : From + 1)} → {(To == Off ? "дом" : To + 1)}  ({Die})";
}

// Пункты 1..24 на экране хранятся как 0..23. Знак определяет владельца.
public sealed record Position
{
    public Variant Variant { get; init; }
    public Opponent Opponent { get; init; }
    public Side Turn { get; init; }
    public int[] Board { get; init; } = new int[24];
    public int[] Bar { get; init; } = [0, 0];
    public int[] Off { get; init; } = [0, 0];
    public int[] Dice { get; init; } = [];
    public int[] Roll { get; init; } = [];
    public int TurnNumber { get; init; } = 1;
    public int FromHead { get; init; }

    [JsonIgnore] public int Sign => Turn == Side.White ? 1 : -1;
    [JsonIgnore] public Side? Winner => Off[0] == 15 ? Side.White : Off[1] == 15 ? Side.Black : null;
    [JsonIgnore] public bool RobotTurn => Turn == Side.Black && Opponent == Opponent.Bot && Winner == null;

    public static Position Initial(Variant variant, Opponent opponent)
    {
        var p = new Position { Variant = variant, Opponent = opponent };
        if (variant == Variant.Long)
        {
            p.Board[23] = 15;
            p.Board[11] = -15;
        }
        else
        {
            foreach (var (index, count) in new[] { (23, 2), (12, 5), (7, 3), (5, 5) })
            {
                p.Board[index] = count;
                p.Board[23 - index] = -count;
            }
        }
        return p;
    }

    // Пройденное расстояние 0..23 от начала пути своей стороны.
    public int Progress(int index, Side side) => side == Side.White ? 23 - index
        : Variant == Variant.Short ? index : (35 - index) % 24;

    public int Point(int progress) => Turn == Side.White ? 23 - progress
        : Variant == Variant.Short ? progress : (35 - progress) % 24;

    public int Pips(Side side) => 25 * Bar[(int)side] + Enumerable.Range(0, 24)
        .Sum(i => Math.Max(0, Board[i] * (side == Side.White ? 1 : -1)) * (24 - Progress(i, side)));

    public void Validate()
    {
        if (!Enum.IsDefined(Variant) || !Enum.IsDefined(Opponent) || !Enum.IsDefined(Turn)
            || Board is not { Length: 24 } || Bar is not { Length: 2 } || Off is not { Length: 2 }
            || Roll is not { Length: 0 or 2 } || Dice is not { Length: <= 4 }
            || TurnNumber < 1 || FromHead is < 0 or > 2
            || Board.Any(n => n is < -15 or > 15) || Bar.Concat(Off).Any(n => n is < 0 or > 15)
            || Roll.Concat(Dice).Any(n => n is < 1 or > 6)
            || Variant == Variant.Long && Bar.Sum() != 0 || Off.Sum() == 30)
            throw new InvalidDataException("Некорректная позиция.");
        for (int s = 0; s < 2; s++)
            if (Board.Sum(n => Math.Max(0, n * (s == 0 ? 1 : -1))) + Off[s] + Bar[s] != 15)
                throw new InvalidDataException("У каждой стороны должно быть 15 шашек.");
        var available = Roll.Length == 2 && Roll[0] == Roll[1] ? Roll.Concat(Roll).ToList() : Roll.ToList();
        if (Dice.Any(d => !available.Remove(d)))
            throw new InvalidDataException("Кости не соответствуют броску.");
    }
}
