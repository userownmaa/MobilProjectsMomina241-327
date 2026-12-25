using System.IO.Compression;
using System.Text;

namespace DuoFiles.Core;

public sealed class ConfirmationRequired(string message) : IOException(message);

public interface IFileOperations
{
    long Size(string path);
    FileBatch Prepare(IEnumerable<string> paths, FileAction action, string? destination = null);
    void Transfer(string source, string destinationDirectory, bool move, bool confirmed = false);
    void Delete(string path, bool confirmed);
}

public sealed class Files : IFileOperations
{
    public event Action<string>? Progress;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string Child(string directory, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.Trim() != name ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['/', '\\', ':']) >= 0)
            throw new ArgumentException("Введите одно имя без пути.");
        return Path.Combine(directory, name);
    }

    private static bool IsFolder(string path)
    {
        var attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Операции с символическими ссылками отключены.");
        return attributes.HasFlag(FileAttributes.Directory);
    }

    public long Size(string path) => Size(path, CancellationToken.None);

    public long Size(string path, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!IsFolder(path)) return new FileInfo(path).Length;
        return Directory.EnumerateFileSystemEntries(path).Sum(child => Size(child, cancellation));
    }

    public static string Rename(string path, string name)
    {
        string target = Child(Path.GetDirectoryName(path)!, name);
        bool folder = IsFolder(path);
        if (path == target) return path;
        bool caseOnly = OperatingSystem.IsWindows() && path.Equals(target, StringComparison.OrdinalIgnoreCase);
        if (Path.Exists(target) && !caseOnly) throw new IOException("Это имя уже занято.");
        if (folder) Directory.Move(path, target);
        else File.Move(path, target);
        return target;
    }

    public static void CreateFolder(string path)
    {
        if (Path.Exists(path)) throw new IOException("Это имя уже занято.");
        Directory.CreateDirectory(path);
    }

    public static void CreateText(string path, string value = "")
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        stream.Write(Utf8.GetBytes(value));
    }

    public static string ReadText(string path)
    {
        if (IsFolder(path) || new FileInfo(path).Length > 2 * 1024 * 1024)
            throw new IOException("Выберите текстовый файл UTF-8 размером до 2 МБ.");
        string text = Utf8.GetString(File.ReadAllBytes(path));
        if (text.Contains('\0')) throw new IOException("Двоичный файл нельзя редактировать как текст.");
        return text.TrimStart('\uFEFF');
    }

    public static void Edit(string path, string value, bool confirmed)
    {
        if (!confirmed) throw new ConfirmationRequired($"Перезаписать {path}?");
        ReadText(path);
        if (Utf8.GetByteCount(value) > 2 * 1024 * 1024) throw new IOException("Лимит редактора — 2 МБ.");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { CreateText(temp, value); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static bool CheckDelete(string path)
    {
        bool directory = IsFolder(path);
        if (directory && Directory.EnumerateFileSystemEntries(path).Any())
            throw new IOException("Папка не пуста. Сначала удалите или переместите её содержимое.");
        return directory;
    }

    public void Delete(string path, bool confirmed)
    {
        bool directory = CheckDelete(path);
        if (!confirmed) throw new ConfirmationRequired($"Безвозвратно удалить {path}?");
        if (directory) Directory.Delete(path, false);
        else File.Delete(path);
    }

    private static (string Target, bool Folder, bool Exists) CheckTransfer(string source, string destinationDirectory)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        string target = Child(Path.GetFullPath(destinationDirectory), Path.GetFileName(source));
        bool folder = IsFolder(source);
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsAndroid()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        // Не допускаем копирование дерева в себя, в том числе через ссылку в пути назначения.
        for (var dir = new DirectoryInfo(destinationDirectory); dir != null; dir = dir.Parent)
        {
            if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Назначение содержит символическую ссылку.");
            if (folder && string.Equals(dir.FullName, source, comparison))
                throw new IOException("Папку нельзя поместить внутрь себя.");
        }
        if (string.Equals(target, source, comparison)) throw new IOException("Источник и назначение совпадают.");
        if (Path.Exists(target))
        {
            if (folder || IsFolder(target)) throw new IOException("Имя занято. Папки не объединяются.");
            return (target, folder, true);
        }
        return (target, folder, false);
    }

    public FileBatch Prepare(IEnumerable<string> paths, FileAction action, string? destination = null)
    {
        var sources = paths.Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))).Distinct().ToArray();
        if (sources.Length == 0) throw new InvalidOperationException("Сначала выберите файл или папку.");
        if (action != FileAction.Delete)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(destination);
            destination = Path.GetFullPath(destination);
            if (!Directory.Exists(destination)) throw new DirectoryNotFoundException(destination);
        }
        var replacements = new HashSet<string>();
        // Проверяем всю группу до первого изменения на диске.
        foreach (var path in sources)
        {
            try
            {
                if (action == FileAction.Delete) CheckDelete(path);
                else if (CheckTransfer(path, destination!).Exists) replacements.Add(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"{Path.GetFileName(path)} — {ex.Message}", ex);
            }
        }
        return new FileBatch(this, action, sources, destination, replacements);
    }

    public void Transfer(string source, string destinationDirectory, bool move, bool confirmed = false)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var (target, folder, exists) = CheckTransfer(source, destinationDirectory);
        if (exists && !confirmed) throw new ConfirmationRequired($"Файл уже существует. Перезаписать {target}?");
        if (move)
        {
            if (folder) Directory.Move(source, target);
            else File.Move(source, target, confirmed);
            Progress?.Invoke(Path.GetFileName(target));
            return;
        }
        string temp = Path.Combine(destinationDirectory, ".duo-" + Guid.NewGuid().ToString("N"));
        try
        {
            Copy(source, temp);
            if (folder) Directory.Move(temp, target);
            else File.Move(temp, target, confirmed);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            else if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private void Copy(string source, string target)
    {
        if (IsFolder(source))
        {
            Directory.CreateDirectory(target);
            foreach (string item in Directory.EnumerateFileSystemEntries(source))
                Copy(item, Path.Combine(target, Path.GetFileName(item)));
            return;
        }
        using var input = File.OpenRead(source);
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        var buffer = new byte[128 * 1024];
        int count, previous = -1;
        while ((count = input.Read(buffer)) > 0)
        {
            output.Write(buffer, 0, count);
            int percent = (int)(100d * input.Position / Math.Max(1, input.Length));
            if (percent != previous) Progress?.Invoke($"{Path.GetFileName(source)} · {percent}%");
            previous = percent;
        }
    }

    public static string ZipList(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        return string.Join("\n", archive.Entries.Select(e => $"{e.FullName}    {Entry.Format(e.Length)}"));
    }
}
