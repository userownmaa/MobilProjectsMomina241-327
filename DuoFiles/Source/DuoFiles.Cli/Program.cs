using System.Text;
using DuoFiles.Core;

Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
try
{
    var list = args.ToList();
    string? Option(string name)
    {
        if (list.Count == 0 || list[0] != name) return null;
        if (list.Count < 2) throw new ArgumentException("После " + name + " нужен путь.");
        string value = Path.GetFullPath(list[1]);
        list.RemoveRange(0, 2);
        return value;
    }
    string statePath = Option("--state") ?? Workspace.DefaultFile;
    string? demo = Option("--demo");
    if (list.FirstOrDefault() == "--help") { Console.WriteLine(Commands.Help); return 0; }
    var workspace = demo != null ? Workspace.Demo(demo) :
        statePath == Workspace.DefaultFile ? Workspace.Open() :
        File.Exists(statePath) ? Workspace.Load(statePath) : Workspace.Demo(Path.Combine(Workspace.Home, "Демо"));
    var files = new Files();
    files.Progress += s => { if (!Console.IsErrorRedirected) Console.Error.Write("\r" + s + "   "); };
    var shell = new Commands(workspace, files);
    void Execute(string[] command, bool interactive)
    {
        string output;
        try { output = shell.Run(command); }
        catch (ConfirmationRequired question) when (interactive)
        {
            Console.Write(question.Message + " [да/нет] ");
            if (Console.ReadLine()?.Trim().ToLowerInvariant() is not ("да" or "yes")) return;
            output = shell.Run([.. command, "--yes"]);
        }
        Console.WriteLine(output);
        shell.State.Save(statePath);
    }
    Execute(list.ToArray(), false);
    if (list.Count == 0)
    {
        Console.WriteLine("Помощь — F1 или help. Выход — exit.");
        while (true)
        {
            Console.Write(shell.State.Active == 0 ? "L> " : "R> ");
            var line = ReadCommand();
            if (line == null || line.Trim() == "exit") break;
            try { Execute(Commands.Split(line), true); }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); }
        }
    }
    return 0;
}
catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }

static string? ReadCommand()
{
    if (Console.IsInputRedirected || Console.IsOutputRedirected) return Console.ReadLine();
    var input = new StringBuilder();
    while (true)
    {
        var k = Console.ReadKey(true);
        if (k.Key == ConsoleKey.Enter) { Console.WriteLine(); return input.ToString(); }
        if (k.Key == ConsoleKey.F1) { Console.WriteLine(); return "help"; }
        if (k.Key == ConsoleKey.Tab && input.Length == 0) { Console.WriteLine(); return "tab"; }
        if (k.Key == ConsoleKey.Backspace && input.Length > 0) { input.Length--; Console.Write("\b \b"); }
        if (!char.IsControl(k.KeyChar)) { input.Append(k.KeyChar); Console.Write(k.KeyChar); }
    }
}
