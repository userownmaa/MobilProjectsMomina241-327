using System.Text.Json;

namespace DuoFiles.Core;

public enum SortBy { Name, Size, Date, Type }
public enum ViewMode { Details, Brief }

public sealed record Entry(string FullPath, string Name, bool Folder, long Size, DateTime Modified, string Kind)
{
    public string SizeText => Folder ? "—" : Format(Size);
    public static string Format(long bytes) => bytes switch
    {
        >= 1073741824 => $"{bytes / 1073741824d:0.##} ГБ",
        >= 1048576 => $"{bytes / 1048576d:0.##} МБ",
        >= 1024 => $"{bytes / 1024d:0.##} КБ",
        _ => $"{bytes} Б"
    };
}

public sealed class Pane
{
    public string DirectoryPath { get; set; } = "";
    public string? Selected { get; set; }
    public List<string> Additional { get; set; } = [];

    public void SelectOnly(string? name)
    {
        Selected = name;
        Additional.Clear();
    }
    public string Filter { get; set; } = "";
    public List<string> History { get; set; } = [];
    public SortBy Sort { get; set; }
    public bool Descending { get; set; }
    public ViewMode View { get; set; }

    public string Resolve(string input) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(input, DirectoryPath));

    public void Go(string path, bool remember = true)
    {
        string target = Resolve(path);
        using var e = Directory.EnumerateFileSystemEntries(target).GetEnumerator();
        e.MoveNext();
        if (remember && target != DirectoryPath)
        {
            History.Add(DirectoryPath);
            if (History.Count > 64) History.RemoveAt(0);
        }
        DirectoryPath = target;
        SelectOnly(null);
        Filter = "";
    }

    public void Up()
    {
        var old = new DirectoryInfo(DirectoryPath);
        if (old.Parent == null) return;
        Go(old.Parent.FullName);
        Selected = old.Name;
    }

    public void Back()
    {
        if (History.Count == 0) throw new InvalidOperationException("История пуста.");
        var path = History[^1];
        History.RemoveAt(History.Count - 1);
        Go(path, false);
    }

    public List<Entry> List(bool showHidden)
    {
        var entries = new List<Entry>();
        foreach (var f in new DirectoryInfo(DirectoryPath).EnumerateFileSystemInfos())
        {
            if (!showHidden && (f.Name.StartsWith('.') || f.Attributes.HasFlag(FileAttributes.Hidden))) continue;
            if (!f.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase)) continue;
            bool folder = f is DirectoryInfo;
            string type = folder ? "Папка" : f.Extension.Length < 2 ? "Файл" : f.Extension[1..].ToUpperInvariant();
            try
            {
                entries.Add(new(f.FullName, f.Name, folder, f is FileInfo file ? file.Length : 0, f.LastWriteTime, type));
            }
            catch (FileNotFoundException) { } // Файл удалён другой программой во время чтения.
        }
        entries.Sort((x, y) =>
        {
            if (x.Folder != y.Folder) return y.Folder.CompareTo(x.Folder);
            int cmp = Sort switch
            {
                SortBy.Size => x.Size.CompareTo(y.Size),
                SortBy.Date => x.Modified.CompareTo(y.Modified),
                SortBy.Type => string.Compare(x.Kind, y.Kind, StringComparison.CurrentCultureIgnoreCase),
                _ => 0
            };
            if (cmp == 0) cmp = string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase);
            return Descending ? -cmp : cmp;
        });
        return entries;
    }
}

public sealed class Workspace
{
    public int Version { get; set; } = 1;
    public Pane[] Panels { get; set; } = [new(), new()];
    public int Active { get; set; }
    public bool ShowHidden { get; set; }
    public bool Dark { get; set; }
    public List<string> Favorites { get; set; } = [];
    public Pane Here => Panels[Active];
    public Pane Other => Panels[1 - Active];
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DuoFiles");
    public static string DefaultFile => Path.Combine(Home, "session.json");
    public static string ManualFile => Path.Combine(Home, "saved.json");

    public void Rename(string path, string newName)
    {
        string target = Files.Rename(path, newName);
        string prefix = path + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string Update(string value) => value.Equals(path, comparison) ? target :
            value.StartsWith(prefix, comparison) ? target + value[path.Length..] : value;

        Favorites = Favorites.Select(Update).Distinct().ToList();
        foreach (var pane in Panels)
        {
            if (pane.DirectoryPath.Equals(Path.GetDirectoryName(path), comparison))
            {
                if (pane.Selected == Path.GetFileName(path)) pane.Selected = newName;
                pane.Additional = pane.Additional.Select(n => n == Path.GetFileName(path) ? newName : n).ToList();
            }
            pane.DirectoryPath = Update(pane.DirectoryPath);
            pane.History = pane.History.Select(Update).ToList();
        }
    }

    public void ToggleStar(string path)
    {
        if (!Favorites.Remove(path)) Favorites.Add(path);
    }

    public static Workspace Demo(string root)
    {
        var state = new Workspace();
        var left = Path.GetFullPath(Path.Combine(root, "Документы"));
        var right = Path.GetFullPath(Path.Combine(root, "Копии"));
        var notes = Path.Combine(left, "Заметки");
        foreach (var directory in new[] { notes, right, Path.Combine(left, "Проекты"), Path.Combine(right, "Архив") })
            Directory.CreateDirectory(directory);
        void Sample(string dir, string file, string value)
        {
            string path = Path.Combine(dir, file);
            if (!File.Exists(path) && !Directory.Exists(path)) Files.CreateText(path, value);
        }
        Sample(left, "План.txt", "Подготовить материалы\nПроверить копии\nПоказать проект\n");
        Sample(left, "Бюджет.csv", "Раздел,Сумма\nКниги,1200\nБилеты,940\n");
        Sample(left, "Данные.json", "{ \"version\": 1, \"ready\": true }");
        Sample(left, ".скрытый.txt", "Этот файл виден при включённом показе скрытых файлов.");
        Sample(notes, "Идеи.md", "# Идеи\n\n- Фильтры\n- Горячие клавиши\n");
        Sample(right, "Пример.txt", "Сюда можно копировать файлы.");
        state.Here.DirectoryPath = left;
        state.Other.DirectoryPath = right;
        state.Favorites = [left, right, notes, Path.Combine(left, "План.txt")];
        return state;
    }

    public void Save(string path)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temporary = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions
            { WriteIndented = true, IgnoreReadOnlyProperties = true }));
            File.Move(temporary, full, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static Workspace Load(string path)
    {
        var w = JsonSerializer.Deserialize<Workspace>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (w is not { Version: 1, Panels.Length: 2, Active: 0 or 1, Favorites: not null }
            || w.Panels.Any(p => p == null || string.IsNullOrEmpty(p.DirectoryPath) || !Path.IsPathFullyQualified(p.DirectoryPath)
                || p.Filter == null || p.History == null || p.Additional == null || !Enum.IsDefined(p.Sort) || !Enum.IsDefined(p.View))
            || w.Favorites.Any(f => string.IsNullOrWhiteSpace(f)))
            throw new InvalidDataException("Неверный формат сеанса.");
        return w;
    }

    public static Workspace Open() => OpenDefault(DefaultFile, out _);

    // Старый интерфейс после ошибки записывал все изменения в session.json.recovery.
    public static Workspace OpenDefault(string path, out string notice)
    {
        notice = "";
        string demo = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "Демо");
        if (!File.Exists(path)) return Demo(demo);
        try { return Load(path); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            string backup = path + "." + Guid.NewGuid().ToString("N") + ".bak";
            File.Copy(path, backup);
            Workspace? recovered = null;
            if (File.Exists(path + ".recovery"))
            {
                try { recovered = Load(path + ".recovery"); }
                catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) { }
            }
            notice = recovered == null
                ? "Открыты демопапки. Прежний сеанс сохранён в файле .bak"
                : "Сеанс восстановлен. Прежний файл сохранён с расширением .bak";
            var result = recovered ?? Demo(demo);
            result.Save(path);
            return result;
        }
    }
}
