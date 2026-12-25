using System.Text.Json;

namespace Nardy.Core;

public sealed class Game
{
    private Position start;
    private readonly List<Move> moves = [];
    public Position Current { get; private set; }
    public IReadOnlyList<Move> Choices { get; private set; } = [];
    public IReadOnlyList<Move> Moves => moves.AsReadOnly();
    public bool CanRoll => Current.Roll.Length == 0 && Current.Winner == null;
    public bool CanEnd => !CanRoll && Choices.Count == 0 && Current.Winner == null;
    public bool CanUndo => moves.Count > 0 && Current.Winner == null;
    public event EventHandler? Changed;
    public const int MaxSeconds = 3600;
    public int TurnSeconds { get; private set; }
    public int RemainingMs { get; private set; }
    public bool Timed => TurnSeconds > 0;
    public bool LastTurnExpired { get; private set; }

    public void SetTimer(int seconds)
    {
        if (seconds is < 0 or > MaxSeconds) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (TurnSeconds == seconds) return;
        TurnSeconds = seconds;
        RemainingMs = seconds * 1000;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Время передаёт интерфейс. Во время паузы и диалогов отсчёта нет.
    public void Elapse(long milliseconds)
    {
        if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
        if (!Timed || Current.Winner != null || CanRoll || CanEnd) return;
        if (milliseconds < RemainingMs) RemainingMs -= (int)milliseconds;
        else NextPlayer(true, true);
    }

    // Один вызов на один заблокированный бросок, без рекурсии при череде пропусков.
    public void Advance()
    {
        if (CanRoll) Roll();
        else if (CanEnd) NextPlayer(true, false);
    }

    public Game(Position position)
    {
        position.Validate();
        start = Current = position;
        Refresh();
    }

    private void Refresh()
    {
        Choices = Rules.For(Current.Variant).LegalMoves(Current);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Roll() => Roll(Random.Shared.Next(1, 7), Random.Shared.Next(1, 7));
    public void Roll(int a, int b)
    {
        if (!CanRoll || a is < 1 or > 6 || b is < 1 or > 6)
            throw new InvalidOperationException("Сейчас нельзя бросить кости.");
        start = Current = Current with { Roll = [a, b], Dice = a == b ? [a, a, a, a] : [a, b] };
        Refresh();
    }

    public void Play(Move move) => Apply(move, false);
    public void PlayAutomatic(Move move) => Apply(move, true);

    private void Apply(Move move, bool automatic)
    {
        if (!Choices.Contains(move)) throw new InvalidOperationException("Недопустимый ход.");
        Current = Rules.After(Current, move);
        moves.Add(move);
        LastTurnExpired = false;
        Choices = Rules.For(Current.Variant).LegalMoves(Current);
        if (automatic && CanEnd) NextPlayer(true, false);
        else Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Undo()
    {
        if (!CanUndo) throw new InvalidOperationException("Нет хода для отмены.");
        moves.RemoveAt(moves.Count - 1);
        Current = moves.Aggregate(start, Rules.After);
        Refresh();
    }

    public void EndTurn()
    {
        if (!CanEnd) throw new InvalidOperationException("Сначала используйте доступные кости.");
        NextPlayer(false, false);
    }

    private void NextPlayer(bool roll, bool expired)
    {
        LastTurnExpired = expired;
        RemainingMs = TurnSeconds * 1000;
        moves.Clear();
        start = Current = Current with
        {
            Turn = Current.Turn == Side.White ? Side.Black : Side.White,
            Roll = [],
            Dice = [],
            FromHead = 0,
            TurnNumber = Current.TurnNumber + 1
        };
        if (roll) Roll();
        else Refresh();
    }

    // Записываем начало хода и шаги, чтобы отмена работала и после перезапуска.
    private sealed record SaveData(int Version, Position Start, Move[] Steps, bool Dark, int TurnSeconds = 0, int RemainingMs = 0);
    public void Save(string path, bool dark)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new SaveData(1, start, [.. moves], dark, TurnSeconds, RemainingMs),
            new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, true);
    }

    public static Game Load(string path, out bool dark)
    {
        var data = JsonSerializer.Deserialize<SaveData>(File.ReadAllText(path));
        if (data is not { Version: 1, Start: not null, Steps.Length: <= 4 })
            throw new InvalidDataException("Сохранение не поддерживается.");
        var game = new Game(data.Start);
        foreach (var m in data.Steps) game.Play(m);
        if (data.TurnSeconds is < 0 or > MaxSeconds || data.RemainingMs < 0 ||
            data.RemainingMs > data.TurnSeconds * 1000)
            throw new InvalidDataException("Некорректное время хода.");
        game.TurnSeconds = data.TurnSeconds;
        game.RemainingMs = data.RemainingMs;
        dark = data.Dark;
        return game;
    }
}

public interface IPlayer
{
    Move Choose(Game game);
}

public sealed class Robot : IPlayer
{
    public Move Choose(Game game) => game.Choices.Count > 0
        ? game.Choices.MaxBy(move => Evaluate(game.Current, move))
        : throw new InvalidOperationException("Нет доступных шагов.");

    // Оценка учитывает выбивание, защищённые пункты и дистанцию до дома.
    private static double Evaluate(Position p, Move m)
    {
        Position next = Rules.After(p, m);
        int enemy = 1 - (int)p.Turn;
        double score = -next.Pips(p.Turn) + next.Off[(int)p.Turn] * 8 + next.Bar[enemy] * 15;
        for (int i = 0; i < 24; i++)
        {
            int n = next.Board[i] * p.Sign;
            if (n <= 0) continue;
            if (p.Variant == Variant.Short) score += n == 1 ? -2 : 3;
            else score += 1.5;
            if (n > 4) score -= 0.5;
        }
        return score;
    }
}
