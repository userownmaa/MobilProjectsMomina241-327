namespace DuoFiles.Core;

public enum FileAction { Copy, Move, Delete }

// Окно и консоль подтверждают один и тот же неизменяемый набор путей.
public sealed class FileBatch
{
    private readonly Files files;
    private readonly FileAction action;
    private readonly string[] sources;
    private readonly string? destination;
    private readonly HashSet<string> replacements;

    internal FileBatch(Files files, FileAction action, string[] sources, string? destination, HashSet<string> replacements)
    {
        this.files = files;
        this.action = action;
        this.sources = sources;
        this.destination = destination;
        this.replacements = replacements;
    }

    public string Verb => action switch
    {
        FileAction.Copy => "Копировать", FileAction.Move => "Перенести", _ => "Удалить"
    };

    public string Question
    {
        get
        {
            string summary = action == FileAction.Delete ? "Удалить без возможности восстановления?" :
                $"{Verb} в папку «{destination}»?";
            string names = string.Join("\n", sources.Select(path => "• " + Path.GetFileName(path) +
                (replacements.Contains(path) ? "  — заменить существующий файл" : "")));
            string warning = replacements.Count == 0 ? "" : $"\nБудет перезаписано файлов: {replacements.Count}.";
            return $"{summary}\nИз папки «{Path.GetDirectoryName(sources[0])}»\nВыбрано: {sources.Length}{warning}\n\n{names}";
        }
    }

    public void Execute()
    {
        int completed = 0;
        foreach (var source in sources)
        {
            try
            {
                if (action == FileAction.Delete) files.Delete(source, true);
                else files.Transfer(source, destination!, action == FileAction.Move, replacements.Contains(source));
                completed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Выполнено {completed} из {sources.Length}. Остановка на «{Path.GetFileName(source)}». {ex.Message}", ex);
            }
        }
    }
}
