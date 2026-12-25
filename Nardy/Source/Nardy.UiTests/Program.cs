using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nardy.Core;
using Nardy.App;

AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .UseHarfBuzz().WithInterFont().SetupWithoutStarting();
Application.Current!.Styles.Add(new FluentTheme());
var temp = Directory.CreateTempSubdirectory("Nardy-ui-");
string state = Path.Combine(temp.FullName, "current.json");
Game Load() => Game.Load(state, out _);
Window window = null!;
void Render(string? name = null)
{
    Dispatcher.UIThread.RunJobs();
    using var image = window.CaptureRenderedFrame();
    if (name != null && Environment.GetEnvironmentVariable("NARDY_SHOTS") is string target)
    {
        Directory.CreateDirectory(target);
#pragma warning disable CS0618
        image!.Save(Path.Combine(target, name + ".png"));
#pragma warning restore CS0618
    }
}
void Open(int w, int h, params string[] parameters)
{
    window = new Window { Width = w, Height = h, Content = new MainView(parameters, temp.FullName) };
    window.Show();
    Render();
}
void Check(bool ok, string action)
{
    if (!ok) throw new Exception(action);
    Console.WriteLine("OK. " + action);
}
IEnumerable<T> Controls<T>() where T : Control => window.GetVisualDescendants().OfType<T>().Where(t => t.IsEffectivelyVisible);
bool Has(string text) => Controls<TextBlock>().Any(x => x.Text == text);
void Tap(Control c, double x = .5, double y = .5)
{
    var pt = c.TranslatePoint(new Point(c.Bounds.Width * x, c.Bounds.Height * y), window)!.Value;
    window.MouseDown(pt, MouseButton.Left);
    window.MouseUp(pt, MouseButton.Left);
    Render();
}
void Click(string name)
{
    var text = Controls<TextBlock>().FirstOrDefault(t => t.Text == name);
    if (text == null) throw new Exception(name + " / " + string.Join(" | ", Controls<TextBlock>().Select(t => t.Text)));
    Tap(text);
}
void Pump(int ms)
{
    using var stop = new CancellationTokenSource(ms);
    Dispatcher.UIThread.MainLoop(stop.Token);
    Render();
}
try
{
    Open(390, 824);
    Render("welcome");
    Check(Has("Длинные") && Has("Короткие") && !Has("С роботом"), "Сначала выбирается вид нард");
    Click("Длинные");
    Render("opponents");
    Check(Has("С роботом") && Has("Вдвоём"), "Выбор соперника");
    Click("Таймер хода  ·  Выкл");
    Click("30 с");
    Render("timer");
    var text = Controls<TextBox>().Single();
    text.Text = "0";
    Click("Применить");
    Check(Has("Введите целое число от 1 до 3600."), "Запрет нулевого лимита");
    text.Text = "2";
    Click("Применить");
    Click("Вдвоём");
    Check(Load().Current is { Variant: Variant.Long, Opponent: Opponent.Local, Roll.Length: 2 } &&
        Load().TurnSeconds == 2, "Автобросок и настройка времени");
    Check(!Has("Передать ход") && !Has("Бросить кости"), "Нет ручных команд");
    Click("☰");
    Pump(2100);
    Click("×");
    Check(Load().Current.TurnNumber == 1, "Пауза в меню");
    Client.SetSuspended(true);
    Pump(2100);
    Check(Load().Current.TurnNumber == 1, "Пауза при сворачивании");
    Client.SetSuspended(false);
    Pump(2120);
    Check(Load().Current is { TurnNumber: 2, Turn: Side.Black, Roll.Length: 2 }, "Лимит передаёт ход с новым броском");
    Click("Таймер");
    Tap(Controls<CheckBox>().Single(), .08);
    Click("Применить");
    Check(!Load().Timed, "Таймер отключён в партии");
    window.Close();

    Open(350, 600);
    Check(Has("Длинные") && Has("Продолжить партию"), "Выбор при повторном запуске");
    Click("Продолжить партию");
    Check(Load().Current.TurnNumber == 2, "Продолжение последней партии");
    window.Close();

    var p = Position.Initial(Variant.Short, Opponent.Local);
    var sample = new Game(p);
    sample.SetTimer(60);
    sample.Roll(5, 3);
    sample.Save(state, false);
    Open(860, 820);
    Click("Продолжить партию");
    Render("desktop");
    window.Width = 390; window.Height = 824;
    Render("mobile");
    window.Width = 800; window.Height = 390;
    Render("landscape");
    window.Close();

    var end = new Position { Off = [13, 12], TurnNumber = 45 };
    end.Board[0] = 2; end.Board[23] = -3;
    sample = new Game(end);
    sample.Roll(1, 1);
    sample.Save(state, false);
    Open(860, 820);
    Click("Продолжить партию");
    Control Board() => Controls<Control>().First(c => c.GetType().Name == "Board");
    Tap(Board(), .87, .87);
    Render("off");
    Click("Снять шашку");
    Pump(380);
    Check(Load().Current.Off[0] == 14, "Снятие в лоток");
    Click("Отменить");
    Check(Load().Current.Off[0] == 13, "Отмена снятия");
    Tap(Board(), .87, .87);
    Tap(Board(), .96, .8);
    Tap(Board(), .87, .87);
    Tap(Board(), .96, .8);
    Pump(400);
    Render("winner");
    Check(Load().Current.Winner == Side.White && Has("Сыграть ещё"), "Победа после снятия мышью");
    window.Close();

    sample = new Game(end with { Turn = Side.Black });
    sample.Roll(1, 1);
    sample.Save(state, true);
    Open(390, 824);
    Click("Продолжить партию");
    Tap(Board(), .87, .1);
    Tap(Board(), .96, .8);
    Check(Load().Current.Off[1] == 12, "Нельзя снять шашку в чужой лоток");
    Tap(Board(), .96, .15);
    Pump(380);
    Check(Load().Current.Off[1] == 13, "Чёрные снимают в верхний лоток");
    window.Close();

    sample = new Game(p);
    sample.Roll(2, 1);
    sample.Save(state, false);
    Open(390, 800);
    Click("Короткие");
    Click("С роботом");
    Check(Load().Current is { Opponent: Opponent.Bot, Variant: Variant.Short }, "Новая партия с роботом");
    window.Close();
    sample = new Game(p with { Turn = Side.Black, Opponent = Opponent.Bot });
    sample.Roll(2, 1);
    sample.Save(state, false);
    Open(390, 800);
    Click("Продолжить партию");
    Pump(1650);
    Check(Load().Current is { Turn: Side.White, TurnNumber: 2, Roll.Length: 2 }, "Робот закончил ход, у белых кости");
}
finally
{
    window?.Close();
    temp.Delete(true);
}
