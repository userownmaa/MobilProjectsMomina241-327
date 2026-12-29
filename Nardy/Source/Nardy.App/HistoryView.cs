using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Nardy.Core;

namespace Nardy.App;
 
public sealed partial class MainView
{
    private static string GameTitle(Game entry) => Mode(entry.Current.Variant) +
        (entry.Current.Opponent == Opponent.Bot ? " · С роботом" : " · Вдвоём");

    private static string Result(Game entry) => entry.Current.Winner is Side winner
        ? $"Победили {SideName(winner).ToLowerInvariant()}" : "Не завершена";

    private void OpenHistory(int page = 0)
    {
        if (playing) Store();
        var list = Stack(9);
        const int perPage = 6;
        var files = new DirectoryInfo(HistoryDirectory).GetFiles("*.json")
            .OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name).ToArray();
        if (files.Length == 0) list.Children.Add(Label("Пока нет записанных партий."));
        foreach (var file in files.Skip(page * perPage).Take(perPage))
        {
            try
            {
                var entry = Game.Load(file.FullName, out _);
                var button = Btn("", () => ShowHistory(file.FullName, entry, page));
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                string status = playing && game.GameId == entry.GameId && entry.Current.Winner == null
                    ? "Сейчас на доске" : Result(entry);
                button.Content = Row("*,Auto", Stack(4,
                    Label(GameTitle(entry), 15, bold: true),
                    Label($"{entry.StartedUtc.ToLocalTime():dd.MM.yy HH:mm:ss} · ход {entry.Current.TurnNumber}", 13, Muted),
                    Label(status, 13, entry.Current.Winner != null && !Dark ? Accent : Muted)), Label("›", 22));
                list.Children.Add(button);
            }
            catch (Exception)
            {
                list.Children.Add(Label($"Не удалось прочитать {file.Name}", 13, Muted, wrap: true));
            }
        }
        if (page > 0) list.Children.Add(Btn("Более новые", () => OpenHistory(page - 1)));
        if ((page + 1) * perPage < files.Length)
            list.Children.Add(Btn("Более ранние", () => OpenHistory(page + 1)));
        list.Children.Add(Btn("Назад", playing ? Menu : ChooseGame));
        Dialog("История партий", list, 480, playing);
    }

    private void ShowHistory(string path, Game entry, int page)
    {
        var list = Stack(9, Label(GameTitle(entry), 16, bold: true),
            Label($"{entry.StartedUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss} · {Result(entry)}", 13, Muted, wrap: true),
            Btn("Сохранить JSON", () => _ = ExportHistory(path), true),
            Btn("К списку партий", () => OpenHistory(page)));
        if (entry.Current.Winner == null && (!playing || entry.GameId != game.GameId))
        {
            list.Children.Add(Btn("Продолжить эту партию", () =>
            {
                // Возобновляем запись с тем же идентификатором.
                var resumed = Game.Load(path, out bool theme);
                dark = theme;
                Attach(resumed);
                warning = null;
                CloseDialog();
                Begin();
            }));
        }
        if (entry.History().FirstOrDefault() is { Number: > 1 } first)
            list.Children.Add(Label($"Старое сохранение. Запись начинается с хода {first.Number}.", 13, Muted, wrap: true));
        foreach (var turn in entry.History())
        {
            var title = $"{turn.Number}. {SideName(turn.Player)}   ·   {string.Join(" и ", turn.Roll)}";
            string steps = string.Join("    ", turn.Steps.Select(m => m.ToString()));
            string outcome = turn.Result switch
            {
                TurnResult.Timeout => "Время истекло",
                TurnResult.Blocked => "Нет ходов",
                TurnResult.Win => "Победа",
                TurnResult.Active => "Ход не завершён",
                _ => ""
            };
            var row = Stack(4, Label(title, 14, bold: true));
            if (steps.Length > 0) row.Children.Add(Label(steps, 14, wrap: true));
            if (outcome.Length > 0) row.Children.Add(Label(outcome, 13, Muted));
            list.Children.Add(Box(row, 10, Soft, 9));
        }
        Dialog("Ходы партии", list, 510, playing);
    }

    private async Task ExportHistory(string path)
    {
        string message;
        try
        {
            var provider = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (provider?.CanSave != true) throw new IOException("Выбор папки недоступен.");
            byte[] data = await File.ReadAllBytesAsync(path);
            using var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить историю партии",
                SuggestedFileName = "Nardy-" + Path.GetFileName(path),
                DefaultExtension = "json",
                FileTypeChoices = [new FilePickerFileType("JSON")
                    { Patterns = ["*.json"], MimeTypes = ["application/json"] }]
            });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await stream.WriteAsync(data);
            message = "Копия сохранена. " + file.Name;
        }
        catch (Exception ex) { message = "Не удалось сохранить копию. " + ex.Message; }
        Dialog("История партии", Stack(10, Label(message, 14, wrap: true),
            Btn("К списку партий", () => OpenHistory())), 440, playing);
    }
}
