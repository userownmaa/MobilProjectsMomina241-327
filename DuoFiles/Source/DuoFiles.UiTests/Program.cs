using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.VisualTree;
using DuoFiles.Core;

// Переход вверх к элементу вне экрана заставляет Avalonia переиспользовать строки.
AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .UseHarfBuzz().WithInterFont().SetupWithoutStarting();
Application.Current!.Styles.Add(new FluentTheme());
var root = Directory.CreateTempSubdirectory("Local-");
try
{
    for (int i = 0; i < 350; i++)
        Directory.CreateDirectory(Path.Combine(root.FullName, "App" + i));
    var home = Path.Combine(root.FullName, "DuoFiles");
    string session = Path.Combine(home, "session.json");
    var window = new Window
    {
        Width = 1120, Height = 720,
        Content = new DuoFiles.App.MainView(["--state", session, "--demo", Path.Combine(home, "Демо")])
    };
    window.Show();
    void Render()
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
    }
    Render();
    IEnumerable<T> Visible<T>() where T : Control => window.GetVisualDescendants().OfType<T>().Where(t => t.IsEffectivelyVisible);
    void Click(Control control, RawInputModifiers mods = RawInputModifiers.None)
    {
        var pt = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(pt, MouseButton.Left, mods);
        window.MouseUp(pt, MouseButton.Left, mods);
        Render();
    }
    void KeyStroke(PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, mods);
        window.KeyReleaseQwerty(key, mods);
        Render();
    }
    void WaitFor(Func<bool> ok, string action)
    {
        for (int i = 0; i < 80 && !ok(); i++) { Thread.Sleep(15); Render(); }
        if (!ok()) throw new Exception(action + ": " + string.Join(" | ", Visible<TextBlock>().Select(t => t.Text)));
        Console.WriteLine("OK. " + action);
    }
    void ButtonClick(string name)
    {
        WaitFor(() => Visible<Button>().Any(b => b.Content as string == name), name);
        Click(Visible<Button>().First(b => b.Content as string == name));
    }
    void Select(string name, RawInputModifiers mods = RawInputModifiers.None) =>
        Click(Visible<TextBlock>().First(t => t.Text == name), mods);
    int Count() => Visible<ListBox>().First().SelectedItems!.Count;
    void Ready() => WaitFor(() => Visible<Button>().First().IsEffectivelyEnabled && !Visible<Button>().Any(b => b.Content as string == "Отмена"), "Панели доступны");
    var initial = Workspace.Load(session);
    string L(string n) => Path.Combine(initial.Here.DirectoryPath, n);
    string R(string n) => Path.Combine(initial.Other.DirectoryPath, n);
    Select("Заметки");
    WaitFor(() => Visible<TextBlock>().Any(t => t.Tag is Entry { Name: "Заметки" } && t.Text == "61 Б"), "Размер в строке");
    File.AppendAllText(L(Path.Combine("Заметки", "Идеи.md")), "a");
    Thread.Sleep(540);
    Select("Заметки");
    WaitFor(() => Visible<TextBlock>().Any(t => t.Tag is Entry { Name: "Заметки" } && t.Text == "62 Б"), "Повторный щелчок");
    Select("Бюджет.csv", RawInputModifiers.Control);
    WaitFor(() => Count() == 2, "Ctrl выделяет файл и папку");
    Select("Заметки", RawInputModifiers.Control);
    WaitFor(() => Count() == 1, "Ctrl снимает выделение");
    Select("Заметки", RawInputModifiers.Control);
    KeyStroke(PhysicalKey.R, RawInputModifiers.Control);
    WaitFor(() => Count() == 2 && Workspace.Load(session).Here.Additional.Count == 1, "Выбор сохранён при обновлении");
    KeyStroke(PhysicalKey.F5);
    ButtonClick("Отмена");
    if (File.Exists(R("Бюджет.csv"))) throw new Exception("Скопировано до согласия");
    ButtonClick("Копировать + F5");
    ButtonClick("Копировать");
    Ready();
    WaitFor(() => File.Exists(R("Бюджет.csv")) && Directory.Exists(R("Заметки")), "Смешанная группа скопирована");
    Select("Проекты");
    Select("Данные.json", RawInputModifiers.Shift);
    WaitFor(() => Count() == 3, "Shift выделяет диапазон");
    KeyStroke(PhysicalKey.F6);
    ButtonClick("Отмена");
    if (!File.Exists(L("Данные.json"))) throw new Exception("Перенесено до согласия");
    KeyStroke(PhysicalKey.F6);
    ButtonClick("Перенести");
    Ready();
    WaitFor(() => File.Exists(R("Данные.json")) && !File.Exists(L("Бюджет.csv")) && Directory.Exists(R("Проекты")), "Перенос группы с заменой");
    Select("Проекты");
    Select("Данные.json", RawInputModifiers.Control);
    KeyStroke(PhysicalKey.F8);
    ButtonClick("Отмена");
    KeyStroke(PhysicalKey.F8);
    ButtonClick("Удалить");
    Ready();
    WaitFor(() => !File.Exists(R("Данные.json")) && !Directory.Exists(R("Проекты")), "Групповое удаление");
    Select("План.txt");
    KeyStroke(PhysicalKey.F2);
    WaitFor(() => Visible<TextBox>().Single().SelectedText == "План", "При переименовании расширение сохранено");
    Visible<TextBox>().Single().Text = "План2.txt";
    ButtonClick("Переименовать");
    WaitFor(() => File.Exists(L("План2.txt")), "F2 переименовала файл");
    Select("Заметки");
    ButtonClick("Переименовать + F2");
    Visible<TextBox>().Single().Text = "Папка";
    ButtonClick("Переименовать");
    WaitFor(() => Directory.Exists(L("Папка")), "Кнопка переименовала папку");
    KeyStroke(PhysicalKey.N, RawInputModifiers.Control);
    Visible<TextBox>().Single().Text = "Новый.txt";
    ButtonClick("Создать");
    Visible<TextBox>().Single().Text = "Первая запись";
    ButtonClick("Сохранить");
    WaitFor(() => File.ReadAllText(L("Новый.txt")) == "Первая запись", "Первое сохранение без вопроса");
    ButtonClick("Копировать + F5");
    ButtonClick("Отмена");
    if (File.Exists(R("Новый.txt"))) throw new Exception("Одиночное копирование до подтверждения");
    KeyStroke(PhysicalKey.F6);
    ButtonClick("Отмена");
    if (!File.Exists(L("Новый.txt"))) throw new Exception("Одиночный перенос до подтверждения");
    ButtonClick("Открыть + F3");
    Visible<TextBox>().Single().Text = "Вторая запись";
    ButtonClick("Сохранить");
    if (File.ReadAllText(L("Новый.txt")) != "Первая запись") throw new Exception("Нет подтверждения правки");
    ButtonClick("Записать");
    WaitFor(() => File.ReadAllText(L("Новый.txt")) == "Вторая запись", "Правка с подтверждением");
    window.Width = 390;
    window.Height = 830;
    Render();
    ButtonClick("•••");
    ButtonClick("Выбрать несколько");
    Select("Папка");
    WaitFor(() => Count() == 2, "Выбор касанием без клавиатуры");
    ButtonClick("•••");
    ButtonClick("Завершить выбор");
    window.Width = 1120;
    window.Height = 720;
    Render();
    for (int i = 0; i < 3; i++)
    {
        var up = window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "↑");
        var point = up.TranslatePoint(new Point(up.Bounds.Width / 2, up.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Render();
    }
    var state = Workspace.Load(session);
    if (state.Here.DirectoryPath != root.FullName || state.Here.Selected != "DuoFiles")
        throw new Exception("Переход вверх не сохранил нужную папку.");
    window.Close();
    Console.WriteLine("OK. Переход из DuoFiles в каталог с 351 папкой.");
}
finally { root.Delete(true); }
