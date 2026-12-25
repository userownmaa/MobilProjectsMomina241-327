using System.Text;
using System.Text.RegularExpressions;

namespace DuoFiles.Core;

public sealed class Commands(Workspace state, IFileOperations operations)
{
    public Workspace State { get; private set; } = state;
    public const string Help = """
        ls                         обе панели
        left | right | tab         активная панель
        cd "путь" | up | back      навигация
        view brief|details         вид
        sort name|date|type|size [desc]
        hidden                     скрытые файлы вкл/выкл
        filter [часть имени]       фильтр или сброс
        mkdir имя | new имя        создать
        cat имя | edit имя "текст"
        rename имя новое_имя       переименовать
        cp имя ... | mv имя ...    на соседнюю панель
        del имя ... | size имя | zip имя
        fav | fav add имя | fav remove № | fav go №
        save [путь] | load [путь]  снимок JSON
        theme | help | exit
        Для подтверждения добавьте --yes в конец команды.
        В Windows: DuoFiles.Cli.exe [--state путь] [--demo папка] [команда]
        """;

    public static string[] Split(string line)
    {
        if (line.Count(c => c == '"') % 2 != 0) throw new ArgumentException("Закройте кавычки.");
        return Regex.Matches(line, "\"\"|\"[^\"]+\"|[^\\s\"]+").Select(m => m.Value.Trim('"')).ToArray();
    }

    public string Run(params string[] args)
    {
        if (args.Length == 0) return Listing();
        bool yes = args[^1] == "--yes";
        if (yes) args = args[..^1];
        string Arg(int i) => args.Length > i ? args[i] : throw new ArgumentException("Не хватает аргумента. См. help.");
        var here = State.Here;
        string PathOf(int i = 1) => Files.Child(here.DirectoryPath, Arg(i));
        string cmd = Arg(0).ToLowerInvariant();
        switch (cmd)
        {
            case "help": case "--help": case "f1": return Help;
            case "left": State.Active = 0; break;
            case "right": State.Active = 1; break;
            case "tab": State.Active = 1 - State.Active; break;
            case "ls": return Listing();
            case "cd": here.Go(Arg(1)); break;
            case "up": here.Up(); break;
            case "back": here.Back(); break;
            case "hidden": State.ShowHidden = !State.ShowHidden; break;
            case "theme": State.Dark = !State.Dark; break;
            case "filter": here.Filter = args.ElementAtOrDefault(1) ?? ""; break;
            case "view": here.View = Parse<ViewMode>(Arg(1)); break;
            case "sort":
                here.Sort = Parse<SortBy>(Arg(1));
                here.Descending = args.ElementAtOrDefault(2) == "desc";
                break;
            case "mkdir": Files.CreateFolder(PathOf()); break;
            case "new": Files.CreateText(PathOf()); break;
            case "cat": return Files.ReadText(PathOf());
            case "edit": Files.Edit(PathOf(), Arg(2), yes); break;
            case "zip": return Files.ZipList(PathOf());
            case "rename":
                if (args.Length != 3) throw new ArgumentException("rename имя новое_имя. Имена с пробелами заключите в кавычки.");
                State.Rename(PathOf(), Arg(2));
                break;
            case "cp": case "mv": case "del":
                var action = cmd switch { "cp" => FileAction.Copy, "mv" => FileAction.Move, _ => FileAction.Delete };
                var batch = operations.Prepare(args.Skip(1).Select(name => Files.Child(here.DirectoryPath, name)),
                    action, State.Other.DirectoryPath);
                if (!yes) throw new ConfirmationRequired(batch.Question);
                batch.Execute();
                break;
            case "size": return $"{operations.Size(PathOf())} Б";
            case "save":
                var path = args.Length > 1 ? here.Resolve(args[1]) : Workspace.ManualFile;
                if (Path.Exists(path) && !yes) throw new ConfirmationRequired($"Перезаписать {path}?");
                State.Save(path);
                return $"Сохранено в {path}";
            case "load": State = Workspace.Load(args.Length > 1 ? here.Resolve(args[1]) : Workspace.ManualFile); break;
            case "fav":
                var fav = State.Favorites;
                if (args.Length == 1) return string.Join("\n", fav.Select((s, i) => $"{i + 1}. {s}"));
                if (Arg(1) == "add")
                {
                    var pathToAdd = here.Resolve(Arg(2));
                    if (!Path.Exists(pathToAdd)) throw new FileNotFoundException("Путь не найден.");
                    if (!fav.Contains(pathToAdd)) fav.Add(pathToAdd);
                }
                else
                {
                    int i = int.Parse(Arg(2)) - 1;
                    if (Arg(1) == "remove") fav.RemoveAt(i);
                    else if (Arg(1) == "go")
                    {
                        if (File.Exists(fav[i])) return Files.ReadText(fav[i]);
                        here.Go(fav[i]);
                    }
                    else throw new ArgumentException("Используйте fav add, remove или go.");
                }
                break;
            default: throw new ArgumentException("Неизвестная команда. См. help.");
        }
        return Listing();
    }

    private static T Parse<T>(string text) where T : struct, Enum =>
        Enum.TryParse<T>(text, true, out var value) && Enum.IsDefined(value)
            ? value : throw new ArgumentException("Неизвестный режим.");

    public string Listing()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 2; i++)
        {
            var pane = State.Panels[i];
            sb.AppendLine($"{(i == State.Active ? "▶" : " ")} {(i == 0 ? "L" : "R")}  {pane.DirectoryPath}");
            try
            {
                foreach (var e in pane.List(State.ShowHidden))
                {
                    var name = (e.Folder ? "▸ " : "  ") + e.Name;
                    sb.AppendLine(pane.View == ViewMode.Brief ? name :
                        $"{name,-28} {e.SizeText,11}  {e.Modified:dd.MM.yy HH:mm}  {e.Kind}");
                }
            }
            catch (Exception ex) { sb.AppendLine(ex.Message); }
        }
        return sb.ToString();
    }
}
