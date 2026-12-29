using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nardy.Core;

public enum TurnResult { Active, Played, Blocked, Timeout, Win }
public sealed record TurnRecord(int Number, Side Player, int[] Roll, Move[] Steps, TurnResult Result);

public sealed partial class Game
{
    private readonly Position initial;
    private readonly List<TurnRecord> completed = [];
    public Guid GameId { get; private set; } = Guid.NewGuid();
    public DateTimeOffset StartedUtc { get; private set; } = DateTimeOffset.UtcNow;

    private TurnRecord RecordTurn(TurnResult result) =>
        new(Current.TurnNumber, Current.Turn, [.. Current.Roll], [.. moves], result);

    public IEnumerable<TurnRecord> History()
    {
        foreach (var turn in completed) yield return turn;
        if (Current.Roll.Length != 0)
            yield return RecordTurn(Current.Winner == null ? TurnResult.Active : TurnResult.Win);
    }

    private sealed record Journal(int Version, Guid GameId, DateTimeOffset StartedUtc,
        Position Initial, TurnRecord[] Turns, Side? Winner, bool Dark, int TurnSeconds, int RemainingMs);

    // private sealed record LegacySave(Position Start, Move[] Steps, bool Dark, int TurnSeconds = 0, int RemainingMs = 0);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private byte[] Serialize(bool dark) => JsonSerializer.SerializeToUtf8Bytes(
        new Journal(2, GameId, StartedUtc, initial, [.. History()], Current.Winner, dark, TurnSeconds, RemainingMs), Json);

    private static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, true);
    }

    public void Save(string path, bool dark) => Write(path, Serialize(dark));

    public string JournalName => $"{StartedUtc:yyyyMMdd-HHmmss}-{GameId:N}.json";

    public void AutoSave(string path, string historyDirectory, bool dark)
    {
        byte[] bytes = Serialize(dark);
        Write(path, bytes);
        Write(Path.Combine(historyDirectory, JournalName), bytes);
    }

    public static Game Load(string path, out bool dark, bool asCopy = false)
    {
        using var file = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = file.RootElement;
        if (!root.TryGetProperty("Version", out var version))
            throw new InvalidDataException("Нет версии сохранения.");
        if (version.GetInt32() == 1)
        {
            var old = root.Deserialize<LegacySave>(Json);
            if (old is not { Start: not null, Steps.Length: <= 4 })
                throw new InvalidDataException("Неверный формат старого сохранения.");
            var legacy = new Game(old.Start);
            foreach (var step in old.Steps) legacy.Play(step);
            legacy.RestoreClock(old.TurnSeconds, old.RemainingMs);
            dark = old.Dark;
            return legacy;
        }
        if (version.GetInt32() != 2 || root.Deserialize<Journal>(Json) is not
            { Initial: not null, Turns: not null } journal || journal.GameId == Guid.Empty)
            throw new InvalidDataException("Сохранение не поддерживается.");

        var game = new Game(journal.Initial);
        if (!asCopy)
        {
            game.GameId = journal.GameId;
            game.StartedUtc = journal.StartedUtc;
        }
        for (int i = 0; i < journal.Turns.Length; i++)
            game.Replay(journal.Turns[i], i == journal.Turns.Length - 1);
        if (game.Current.Winner != journal.Winner)
            throw new InvalidDataException("Результат партии не совпадает с историей.");
        game.RestoreClock(journal.TurnSeconds, journal.RemainingMs);
        dark = journal.Dark;
        return game;
    }

    private void RestoreClock(int limit, int left)
    {
        if (limit is < 0 or > MaxSeconds || left < 0 || left > limit * 1000)
            throw new InvalidDataException("Некорректное время хода.");
        TurnSeconds = limit;
        RemainingMs = left;
    }

    private void Replay(TurnRecord turn, bool last)
    {
        if (turn is not { Roll.Length: 2, Steps.Length: <= 4 } ||
            turn.Number != Current.TurnNumber || turn.Player != Current.Turn)
            throw new InvalidDataException("Нарушена последовательность ходов.");
        if (CanRoll) Roll(turn.Roll[0], turn.Roll[1]);
        else if (!Current.Roll.SequenceEqual(turn.Roll))
            throw new InvalidDataException("Бросок не совпадает с начальной позицией.");
        foreach (var step in turn.Steps) Play(step);
        switch (turn.Result)
        {
            case TurnResult.Active when last && Current.Winner == null:
            case TurnResult.Win when last && Current.Winner != null:
                return;
            case TurnResult.Timeout when Current.Winner == null && !CanEnd:
                NextPlayer(false, true);
                break;
            case TurnResult.Blocked when CanEnd && moves.Count == 0:
            case TurnResult.Played when CanEnd && moves.Count > 0:
                EndTurn();
                break;
            default:
                throw new InvalidDataException($"Неверный результат хода {turn.Number}.");
        }
    }
}
