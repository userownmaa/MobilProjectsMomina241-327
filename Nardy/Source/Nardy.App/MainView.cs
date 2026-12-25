using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nardy.Core;

namespace Nardy.App;

public sealed partial class MainView : Screen
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nardy");
    private readonly string Auto, Snapshot, HistoryDirectory;
    private readonly Robot robot = new();
    private Game game = null!;
    private int? chosen;
    private bool dark, playing, suspended, initialized;
    private readonly DispatcherTimer pulse = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private long lastTime, waiting;
    private int savedSecond;
    private TextBlock? clock;
    private Board? board;
    private Lift? lift;
    private int pendingSeconds;
    private static string TimeText(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";
    private int SecondsLeft => (game.RemainingMs + 999) / 1000;
    private string? warning;
    protected override bool Dark => dark;
    protected override IBrush Accent => Paint(Dark ? "#187C70" : "#12675D");
    private Position P => game.Current;
    private static string SideName(Side side) => side == Side.White ? "Белые" : "Чёрные";
    private static string Mode(Variant variant) => variant == Variant.Short ? "Короткие" : "Длинные";

    public MainView(string[] args, string? storage = null)
    {
        Auto = Path.Combine(storage ?? Folder, "current.json");
        HistoryDirectory = Path.Combine(storage ?? Folder, "History");
        Snapshot = Path.Combine(storage ?? Folder, "saved.json");
        bool fresh = args.Any(a => a is "--new" or "--short" or "--long" or "--local" or "--bot");
        var rules = args.Contains("--long") ? Variant.Long : Variant.Short;
        var opponent = args.Contains("--local") ? Opponent.Local : Opponent.Bot;
        try
        {
            string path = args.Contains("--load") ? Snapshot : Auto;
            Attach((!fresh && File.Exists(path)) || args.Contains("--load")
                ? Game.Load(path, out dark, asCopy: args.Contains("--load")) : new Game(Position.Initial(rules, opponent)));
        }
        catch (Exception ex)
        {
            warning = "Ошибка загрузки. " + ex.Message;
            Attach(new Game(Position.Initial(rules, opponent)));
        }
        SizeChanged += (_, _) => Draw();
        pulse.Tick += (_, _) => Tick();
        DialogOpened += () => { if (playing) Store(); };
        Dismissed += () => lastTime = Environment.TickCount64;
        AttachedToVisualTree += (_, _) =>
        {
            Client.SuspensionChanged += Suspend;
            lastTime = Environment.TickCount64;
            pulse.Start();
            if (initialized) return;
            initialized = true;
            Focus();
            if (args.Contains("--help")) { Begin(); Help(); }
            else if ((fresh || args.Contains("--load")) && warning == null) Begin();
            else ChooseGame();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            pulse.Stop();
            Client.SuspensionChanged -= Suspend;
            if (playing) Store();
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (IsModal || !playing || suspended) return;
            e.Handled = true;
            if (e.Key == Key.F1) Help();
            else if (e.Key == Key.N) ChooseGame();
            else if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control)) SaveSlot();
            else if (e.Key == Key.O && e.KeyModifiers.HasFlag(KeyModifiers.Control)) Restore();
            else if (!P.RobotTurn && e.Key == Key.Z && game.CanUndo) Undo();
            else if (!P.RobotTurn && e.Key == Key.Space) Primary();
            else e.Handled = false;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Draw();
    }

    private void Attach(Game next)
    {
        if (game != null) game.Changed -= Updated;
        game = next;
        lift = null;
        waiting = 0;
        chosen = null;
        game.Changed += Updated;
    }

    private void Store()
    {
        try { game.AutoSave(Auto, HistoryDirectory, Dark); }
        catch (Exception ex) { warning = "Не удалось сохранить. " + ex.Message; }
    }

    private void Begin()
    {
        playing = true;
        lastTime = Environment.TickCount64;
        if (game.CanRoll || game.CanEnd) game.Advance();
        else Updated(this, EventArgs.Empty);
    }

    private void Suspend(bool pause)
    {
        suspended = pause;
        lastTime = Environment.TickCount64;
        if (pause && playing) Store();
    }

    private void Updated(object? sender, EventArgs args)
    {
        chosen = null;
        waiting = 0;
        savedSecond = SecondsLeft;
        Store();
        Draw();
        lastTime = Environment.TickCount64;
    }

    private void Tick()
    {
        long now = Environment.TickCount64;
        long elapsed = now - lastTime;
        lastTime = now;
        if (lift != null)
        {
            board?.InvalidateVisual();
            if (now - lift.Started >= 340)
            {
                lift = null;
                pulse.Interval = TimeSpan.FromMilliseconds(65);
            }
        }
        if (!playing || suspended || IsModal || P.Winner != null) return;
        waiting += elapsed;
        if (game.CanEnd)
        {
            if (waiting >= 750) game.Advance();
            return;
        }
        int turn = P.TurnNumber;
        game.Elapse(elapsed);
        if (turn != P.TurnNumber) return;
        if (game.Timed && clock != null)
        {
            int remaining = SecondsLeft;
            clock.Text = TimeText(remaining);
            clock.Foreground = remaining <= 5 ? Paint(Dark ? "#FFB48C" : "#B33827") : Ink;
            if (savedSecond - remaining >= 5) { Store(); savedSecond = remaining; }
        }
        if (P.RobotTurn && waiting >= 520) Play(robot.Choose(game));
    }

    private void Play(Move move)
    {
        if (move.To == Move.Off)
        {
            lift = new Lift(move.From, Math.Abs(P.Board[move.From]), P.Turn, Environment.TickCount64);
            pulse.Interval = TimeSpan.FromMilliseconds(16);
        }
        game.PlayAutomatic(move);
    }

    private void Undo()
    {
        if (!P.RobotTurn && game.CanUndo) { lift = null; game.Undo(); }
    }

    private void PointTapped(int index)
    {
        if (!playing || suspended || P.RobotTurn || game.CanRoll || game.CanEnd || IsModal || P.Winner != null) return;
        int turn = P.TurnNumber;
        if (game.Timed) Tick();
        if (P.TurnNumber != turn) return;
        var options = game.Choices.Where(m => m.From == Source && m.To == index).OrderBy(m => m.Die).ToArray();
        if (options.Length == 1) { Play(options[0]); return; }
        if (options.Length > 1)
        {
            Dialog("Какую кость сыграть?", Stack(8, options.Select(m => Btn(m.ToString(), () =>
                { CloseDialog(); Play(m); })).ToArray()));
            return;
        }
        chosen = index != chosen && game.Choices.Any(m => m.From == index) ? index : null;
        Draw();
    }

    private int? Source => P.Bar[(int)P.Turn] > 0 ? Move.Bar : chosen;
    private bool CanTakeOff => game.Choices.Any(m => m.From == Source && m.To == Move.Off);

    private void Primary()
    {
        if (P.RobotTurn) return;
        if (P.Winner != null) ChooseGame();
        else if (CanTakeOff) PointTapped(Move.Off);
    }

    private void Draw()
    {
        ApplyTheme();
        Body.Children.Clear();
        bool flat = Bounds.Height is > 0 and < 500 && Bounds.Width > Bounds.Height;
        double gap = Narrow || flat ? 8 : 14;
        string mode = Mode(P.Variant) + (P.Opponent == Opponent.Local ? "  ·  Вдвоём" : "  ·  С роботом");
        var title = Stack(1, Label("Нарды", Narrow ? 22 : 27, bold: true), Label(mode, 13, Muted));
        var top = Row("*,Auto,Auto", title, Btn(Narrow ? "Новая" : "Новая партия", ChooseGame), Pad(Btn("☰", Menu, tip: "Меню"), 8));
        string hint = P.Winner is Side win ? $"Победили {SideName(win).ToLowerInvariant()}!" :
            game.CanEnd ? "Нет ходов · пропуск" :
            P.RobotTurn ? "Робот обдумывает ход…" :
            Source == Move.Bar ? "Верните шашку с бара" :
            Source == null ? "Выберите шашку в золотой рамке" :
            CanTakeOff ? "Снимите шашку в лоток справа" : "Выберите зелёный пункт";
        var undo = Btn("Отменить", Undo, tip: "Z");
        undo.IsEnabled = game.CanUndo && !P.RobotTurn;
        var settings = Btn("Таймер", () => Settings());
        var buttons = P.Winner != null ? Row("*", Btn("Сыграть ещё", ChooseGame, true))
            : CanTakeOff && !P.RobotTurn ? Row("*,1.4*", Pad(undo, 0, 0, 6), Btn("Снять шашку", Primary, true))
            : Row("*,*", Pad(undo, 0, 0, 6), settings);
        string info = $"Ход {P.TurnNumber} · {SideName(P.Turn)}" +
            (game.LastTurnExpired ? "   ·   Время соперника истекло" :
                game.Moves.Count > 0 ? "    " + string.Join("   ", game.Moves) : "");
        var instruction = Label(warning ?? hint, Narrow ? 15 : 17, bold: true, wrap: true);
        instruction.Height = flat || Bounds.Width < 360 ? 40 : Narrow ? 22 : 25;
        var status = Stack(3, instruction, Label(info, 12, Muted));
        board = new Board(game, chosen, PointTapped, lift);
        clock = null;
        Grid layout;
        if (flat)
        {
            var side = Stack(5, Row("*,Auto", Label(Mode(P.Variant), 16, bold: true), Btn("☰", Menu)),
                Player(Side.Black, true), Player(Side.White, true), status, buttons);
            layout = Row("*,232", board, Pad(new ScrollViewer { Content = side }, 10));
        }
        else
        {
            var actions = Narrow ? (Control)Stack(10, status, buttons) : Row("*,290", status, buttons);
            layout = Column("Auto,Auto,*,Auto,Auto", top, Pad(Player(Side.Black), 0, gap, 0, gap),
                board, Pad(Player(Side.White), 0, gap, 0, gap), actions);
        }
        layout.Margin = new Thickness(Narrow || flat ? 10 : 24);
        layout.MaxWidth = 1080;
        Body.Children.Add(layout);
    }

    private Control Player(Side side, bool compact = false)
    {
        bool active = P.Turn == side && P.Winner == null;
        var chip = new Border
        {
            Width = 23,
            Height = 23,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(2),
            Background = Paint(side == Side.White ? "#FFF3D8" : "#192937"),
            BorderBrush = Paint(side == Side.White ? "#D5BC8F" : "#506679")
        };
        string name = SideName(side) + (P.Opponent == Opponent.Bot && side == Side.Black ? " · Робот" : "");
        if (compact && side == Side.Black && P.Opponent == Opponent.Bot) name = "Робот";
        var details = Label($"{P.Pips(side)} пипс.    {P.Off[(int)side]}/15", 13, Muted);
        Control timer = new Border();
        if (active && game.Timed)
        {
            clock = Label(TimeText(SecondsLeft), 15, bold: true);
            timer = Pad(Box(clock, 4, Soft, 6), 4, 0, 7);
        }
        var playerName = Label(name, Narrow || compact ? 13 : 15, bold: true);
        var row = compact
            ? Row("Auto,*,Auto", chip, Pad(Stack(1, playerName, details), 7), timer)
            : Row("Auto,*,Auto,Auto", chip, Pad(playerName, 7), timer, details);
        var fill = active ? Paint(Dark ? "#16564F" : "#B5EDDA") : Card;
        var panel = Box(row, 10, fill);
        panel.Height = compact ? 58 : 50;
        panel.Name = side == Side.White ? "WhitePlayer" : "BlackPlayer";
        return panel;
    }

    private void ChooseGame()
    {
        pendingSeconds = game.TurnSeconds;
        var list = Stack(10, Label("Шаг 1 из 2   ·   Вид нард", 14, Muted, true));
        void Option(Variant v, string text)
        {
            var b = Btn("", () => ChooseOpponent(v));
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.Content = Row("*,Auto", Stack(4, Label(Mode(v), 18, bold: true),
                Label(text, 13, Muted, wrap: true)), Label("›", 24, Accent));
            b.Padding = new Thickness(15, 13);
            list.Children.Add(b);
        }
        Option(Variant.Long, "Все шашки на голове. Без выбивания.");
        Option(Variant.Short, "Можно выбивать одиночные шашки.");
        if (warning != null) list.Children.Add(Label(warning, 13, Muted, wrap: true));
        if (playing || (File.Exists(Auto) && warning == null))
        {
            list.Children.Add(Pad(Btn("Продолжить партию", () =>
            {
                CloseDialog();
                if (!playing) Begin();
            }, true), 0, 6));
            list.Children.Add(Label($"{Mode(P.Variant)} · {(P.Opponent == Opponent.Local ? "Вдвоём" : "С роботом")} · ход {P.TurnNumber}", 13, Muted));
        }
        if (Directory.Exists(HistoryDirectory))
            list.Children.Add(Btn("История партий", () => OpenHistory()));
        Dialog("Нарды", list, 440, playing);
    }

    private void ChooseOpponent(Variant variant)
    {
        var list = Stack(10, Label("Шаг 2 из 2   ·   Соперник", 14, Muted, true),
            Btn("С роботом", () => New(variant, Opponent.Bot), true),
            Btn("Вдвоём", () => New(variant, Opponent.Local)),
            Label("Белые начинают. Кости выпадут автоматически.", 14, Muted, wrap: true),
            Pad(Btn(pendingSeconds == 0 ? "Таймер хода  ·  Выкл" : "Таймер хода  ·  " + TimeText(pendingSeconds),
                () => Settings(variant)), 0, 6),
            Btn("←  Назад", ChooseGame));
        Dialog(Mode(variant) + " нарды", list, 440, playing);
    }

    private void Settings(Variant? setup = null)
    {
        int initial = setup.HasValue ? pendingSeconds : game.TurnSeconds;
        var enabled = new CheckBox { Content = "Ограничить время хода", IsChecked = initial > 0 };
        var input = new TextBox { Text = (initial > 0 ? initial : 30).ToString(), MinHeight = 42 };
        var error = Label("", 13, Paint("#D85B46"), wrap: true);
        Button Preset(int seconds) => Btn(seconds + " с", () =>
        {
            enabled.IsChecked = true;
            input.Text = seconds.ToString();
        });
        var presets = Row("*,*,*", Pad(Preset(15), 0, 0, 4), Pad(Preset(30), 0, 0, 4), Preset(60));
        input.IsEnabled = initial > 0;
        enabled.IsCheckedChanged += (_, _) => input.IsEnabled = enabled.IsChecked == true;
        void Back()
        {
            if (setup is Variant v) ChooseOpponent(v);
            else CloseDialog();
        }
        void Apply()
        {
            if (enabled.IsChecked == true && (!int.TryParse(input.Text, out int n) || n is < 1 or > Game.MaxSeconds))
            {
                error.Text = "Введите целое число от 1 до 3600.";
                return;
            }
            int seconds = enabled.IsChecked == true ? int.Parse(input.Text!) : 0;
            if (setup.HasValue) pendingSeconds = seconds;
            else game.SetTimer(seconds);
            Back();
        }
        Dialog("Таймер хода", Stack(8, enabled, Label("Секунд на весь ход, включая дубль", 14, Muted, wrap: true),
            input, presets, Label("По истечении времени сделанные шаги сохраняются, оставшиеся кости сгорают. В меню отсчёт на паузе.", 13, Muted, wrap: true),
            error, Row("*,*", Pad(Btn("Назад", Back), 0, 0, 5), Btn("Применить", Apply, true))), 440, !setup.HasValue);
    }

    private void New(Variant v, Opponent o)
    {
        void Start()
        {
            var next = new Game(Position.Initial(v, o));
            next.SetTimer(pendingSeconds);
            Attach(next);
            warning = null;
            CloseDialog();
            Begin();
        }
        if (P.Winner == null && (P.TurnNumber > 1 || game.Moves.Count > 0))
            Dialog("Новая партия", Stack(12, Label("Заменить текущую партию? Автосохранение обновится.", 15, wrap: true),
                Row("*,*", Pad(Btn("Назад", () => ChooseOpponent(v)), 0, 0, 5), Btn("Начать", Start, true))), 440, playing);
        else Start();
    }

    private void Menu() => Dialog("Меню", Stack(8,
        Btn("Новая партия", ChooseGame),
        Btn("Таймер хода", () => Settings()),
        Btn("История партий", () => OpenHistory()),
        Btn("Сохранить партию", SaveSlot),
        Btn("Загрузить партию", Restore),
        Btn(Dark ? "Светлая тема" : "Тёмная тема", () => { dark = !dark; CloseDialog(); Store(); Draw(); }),
        Btn("Правила и управление", Help)));

    private void SaveSlot()
    {
        void Save() { game.Save(Snapshot, Dark); Notice("Партия сохранена", "В меню доступна команда «Загрузить партию»."); }
        if (File.Exists(Snapshot)) Confirm("Заменить сохранённую партию?", "Сохранить", Save);
        else Guard(Save);
    }

    private void Restore()
    {
        if (!File.Exists(Snapshot)) { Notice("Загрузка", "Сначала сохраните партию через меню."); return; }
        Confirm("Заменить текущую партию сохранённой?", "Загрузить", () =>
        {
            Attach(Game.Load(Snapshot, out dark, asCopy: true));
            warning = null;
            Begin();
        });
    }

    private void Help() => Notice("Правила и управление", """
        Цель — первым снять все 15 шашек. Кости выпадают автоматически в начале хода. Когда шагов больше нет, ход переходит сопернику. Выберите шашку и нажмите на зелёный пункт. Каждая кость задаёт один шаг, дубль даёт четыре. Нужно использовать максимум костей. Если можно сыграть только одну, берётся старшая.

        В «Истории партий» доступны броски и шаги обеих сторон. Для каждой игры автоматически создаётся свой JSON. Откройте запись и нажмите «Сохранить JSON», чтобы выбрать папку для копии.

        Таймер в меню ограничивает весь ход. По окончании времени ход переходит сопернику. Меню и сворачивание игры приостанавливают отсчёт.

        Короткие. Белые идут от 24 к 1, чёрные от 1 к 24. На пункт с двумя чужими шашками заходить нельзя. Одиночная шашка уходит на бар. Шашки с бара вводятся первыми.

        Длинные. Обе стороны идут в сторону меньших номеров. Белые начинают на 24, чёрные на 12 и после 1 идут на 24. Чужие пункты закрыты. С головы снимают одну шашку за ход, на первом дубле 3, 4 или 6 можно две. Нельзя запереть все шашки соперника шестью пунктами.

        Соберите все шашки на последних шести пунктах. Нажмите на шашку и «Снять шашку». Кость больше нужной позволяет снять самую дальнюю шашку. Пипсы показывают оставшееся расстояние.

        Пробел — снять выбранную шашку. Можно также нажать на свой лоток справа. Z — отмена шага, N — новая партия, Ctrl+S/O — запись и загрузка, F1 — справка.
        Nardy.Desktop.exe [--long|--short] [--bot|--local] [--new|--load] [--help]
        """);
}
