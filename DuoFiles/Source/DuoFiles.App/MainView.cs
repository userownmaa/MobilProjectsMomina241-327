using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DuoFiles.Core;

namespace DuoFiles.App;

public sealed partial class MainView : Screen
{
    private readonly Files files = new();
    private readonly string session;
    private readonly Commands shell;
    private readonly Border[] frames = new Border[2];
    private readonly ListBox[] lists = new ListBox[2];
    private TextBlock status = null!;
    private string message = "";
    private bool busy;
    private readonly bool[] touchSelect = new bool[2];
    private readonly Dictionary<string, string> sizes = new();
    private readonly HashSet<string> measuring = [];
    private readonly SemaphoreSlim sizeWorkers = new(2);
    private CancellationTokenSource scans = new();

    private static string Caption(string name, string key) => name + " + " + key;
    private Button? favoriteButton;

    private void UpdateFavoriteButton()
    {
        if (favoriteButton == null) return;
        bool selected = Current.Selected != null && Current.Additional.Count == 0;
        bool starred = selected && State.Favorites.Contains(Path.Combine(Current.DirectoryPath, Current.Selected!));
        string title = starred ? "Убрать ★" : "В избранное";
        favoriteButton.Content = Caption(title, "Ctrl+D");
        favoriteButton.IsEnabled = selected;
        ToolTip.SetTip(favoriteButton, starred ? "Убрать из избранного (Ctrl+D)" : "Добавить в избранное (Ctrl+D)");
    }

    private Workspace State => shell.State;
    private Pane Current => State.Here;
    private string Selected => Current.Additional.Count > 0
        ? throw new InvalidOperationException("Для этого действия выберите один объект.")
        : Current.Selected is string item ? Files.Child(Current.DirectoryPath, item)
        : throw new InvalidOperationException("Сначала выберите файл или папку.");
    protected override bool Dark => State.Dark;
    protected override IBrush Accent => Paint(Dark ? "#406BE0" : "#3156CD");
    private bool Stacked => Narrow && Bounds.Height > Bounds.Width * .78;
    private bool Compact => Bounds.Width < 940;
    private static readonly string[] SortNames = ["Имя", "Размер", "Дата", "Тип"];

    public MainView(string[] args)
    {
        string? Value(string flag) => args.SkipWhile(s => s != flag).Skip(1).FirstOrDefault();
        session = Value("--state") ?? Workspace.DefaultFile;
        Workspace state;
        bool failed = false;
        try
        {
            state = Value("--demo") is string sample ? Workspace.Demo(sample)
                : session == Workspace.DefaultFile ? Workspace.OpenDefault(session, out message)
                : File.Exists(session) ? Workspace.Load(session) : Workspace.Demo(Path.Combine(Workspace.Home, "Демо"));
            if (Value("--left") is string left) state.Panels[0].Go(left);
            if (Value("--right") is string right) state.Panels[1].Go(right);
        }
        catch (Exception ex)
        {
            state = Workspace.Demo(Path.Combine(Workspace.Home, "Демо"));
            message = "Ошибка загрузки. " + ex.Message;
            failed = true;
            session = Workspace.DefaultFile + "." + Guid.NewGuid().ToString("N") + ".recovery";
        }
        shell = new Commands(state, files);
        files.Progress += s => Dispatcher.UIThread.Post(() => { if (busy) ShowStatus(s); });
        SizeChanged += (_, e) =>
        {
            if (e.PreviousSize.Width != e.NewSize.Width || (e.PreviousSize.Height > e.PreviousSize.Width * .78) != Stacked)
                Draw();
        };
        AttachedToVisualTree += (_, _) =>
        {
            if (args.Contains("--help")) Help();
            else if (args.Contains("--console")) Terminal();
            else if (failed) Notice("Запущен демонстрационный сеанс", message);
            else { Store(); Focus(); }
        };
        DetachedFromVisualTree += (_, _) => CancelScans();
        AddHandler(KeyDownEvent, Keys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Draw();
    }

    private void Store()
    {
        try { State.Save(session); }
        catch (Exception ex) { ShowStatus("Ошибка сохранения. " + ex.Message); }
    }

    private void ShowStatus(string text)
    {
        message = text;
        status.Text = text.Length > 0 ? text : DefaultStatus();
        ToolTip.SetTip(status, status.Text);
    }

    private string DefaultStatus()
    {
        string title = State.Active == 0 ? Stacked ? "Сверху" : "Слева" : Stacked ? "Снизу" : "Справа";
        string choice = Current.Additional.Count > 0 ? $"Выбрано: {1 + Current.Additional.Count}" :
            Current.Selected ?? "Выберите объект";
        return $"{title}   ·   {choice}   →   {Path.GetFileName(State.Other.DirectoryPath)}";
    }

    private void Refresh(string note = "")
    {
        CancelScans();
        sizes.Clear();
        message = note;
        Draw();
        Store();
    }

    private void Active(int index)
    {
        State.Active = index;
        for (int i = 0; i < 2; i++)
            frames[i].BorderBrush = State.Active == i ? Accent : Edge;
        UpdateFavoriteButton();
        ShowStatus("");
        Store();
    }

    private void Draw()
    {
        ApplyTheme();
        Body.Children.Clear();
        var header = Header();
        var a = PanelView(0);
        var b = PanelView(1);
        var panes = Stacked ? Column("*,*", Pad(a, 0, 0, 0, 4), Pad(b, 0, 4))
            : Row("*,*", Pad(a, 0, 0, 6), Pad(b, 6));
        status = Label("", 13, Muted);
        ShowStatus(message);
        var layout = Column("Auto,*,Auto,Auto", Pad(header, 0, 0, 0, Compact ? 8 : 16),
            panes, Pad(status, 3, 7, 0, 7), Actions());
        layout.Margin = new Thickness(Compact ? 9 : 20);
        Body.Children.Add(layout);
        if (!IsModal && !busy && this.IsAttachedToVisualTree()) Focus();
    }

    private Control Header()
    {
        var mark = Box(Row("*,*", Pad(Box(new Border { Width = 8, Height = 19 }, 0, Brushes.White, 2), 0, 0, 2),
            Pad(Box(new Border { Width = 8, Height = 19 }, 0, Paint("#81E0EC"), 2), 2)), 10, Accent, 10);
        var logo = Row("Auto,*", mark, Pad(Label("DuoFiles", Narrow ? 18 : 23, bold: true), 9));
        var star = Btn(Compact ? "★" : "★  Избранное", Favorites, tip: "Избранное");
        var add = Btn(Compact ? "+" : "+  Создать", CreateMenu, true, "Создать файл или папку");
        var menu = Btn("☰", Menu, tip: "Меню");
        if (Compact) return Row("*,Auto,Auto,Auto", logo, star, Pad(add, 6), Pad(menu, 6));
        return Row("*,Auto,Auto,Auto,Auto,Auto", logo, Btn("Консоль", Terminal), Pad(star, 8),
            Pad(Btn("Обновить", () => Refresh()), 8), Pad(add, 8), Pad(menu, 8));
    }

    private Control Actions()
    {
        Button Key(string title, string shortcut, Action run, bool primary = false)
        {
            var b = Btn(Caption(title, shortcut), run, primary, shortcut);
            b.Padding = new Thickness(3, 5);
            b.FontSize = Narrow ? 12 : Compact ? 13 : 14;
            return Pad(b, 2, 2, 2, 0);
        }
        var rename = Key("Переименовать", "F2", Rename);
        var open = Key("Открыть", "F3", Open);
        var copy = Key("Копировать", "F5", () => Transfer(false));
        var move = Key("Перенести", "F6", () => Transfer(true));
        var fav = favoriteButton = Key("В избранное", "Ctrl+D", ToggleStar);
        UpdateFavoriteButton();
        var del = Key("Удалить", "F8", Delete);
        del.Foreground = Paint(Dark ? "#FF9393" : "#B23645");
        if (Narrow)
            return Stack(2, Row("*,*", rename, open), Row("*,*", copy, move), Row("*,*", fav, del));
        if (Compact) return Stack(3, Row("1.2*,*,*", rename, open, copy), Row("*,1.2*,*", move, fav, del));
        return Row("1.5*,1*,1.2*,1.15*,1.5*,1*", rename, open, copy, move, fav, del);
    }

    private Border PanelView(int index)
    {
        var pane = State.Panels[index];
        bool active = index == State.Active;
        Button Tool(string label, Action action, string hint)
        {
            var b = Btn(label, () => { Active(index); action(); }, tip: hint);
            b.Padding = new Thickness(9, 3);
            b.FontSize = 17;
            return b;
        }
        var back = Tool("←", () => { pane.Back(); Refresh(); }, "Назад");
        var up = Tool("↑", () => { pane.Up(); Refresh(); }, "Вверх");
        var settings = Tool("•••", PanelMenu, "Режим, сортировка, фильтр и путь");
        var path = Tool("", PathDialog, "Ввести путь");
        string title = Path.GetFileName(pane.DirectoryPath);
        var folder = Label(title.Length > 0 ? title : pane.DirectoryPath, 15, bold: true);
        path.Content = Compact ? folder : Stack(1, folder, Label(pane.DirectoryPath, 11, Muted));
        path.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ToolTip.SetTip(path, pane.DirectoryPath);
        var header = Row("Auto,Auto,*,Auto", back, Pad(up, 4), Pad(path, 5, 0, 5), settings);
        var list = lists[index] = new ListBox
        {
            SelectionMode = SelectionMode.Multiple | (touchSelect[index] ? SelectionMode.Toggle : 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = new FuncDataTemplate<Entry>((e, _) => e is null ? null : ItemRow(e, pane), false)
        };
        List<Entry> items = [];
        string? error = null;
        try { items = pane.List(State.ShowHidden); }
        catch (Exception ex) { error = ex.Message; }
        list.ItemsSource = items;
        var names = pane.Additional.ToHashSet();
        if (pane.Selected != null) names.Add(pane.Selected);
        var restored = items.Where(e => names.Contains(e.Name)).ToList();
        var selected = restored.FirstOrDefault();
        list.SelectedItems = restored;
        void SyncSelection()
        {
            var entries = list.SelectedItems!.OfType<Entry>().ToList();
            pane.Selected = entries.FirstOrDefault()?.Name;
            pane.Additional = entries.Skip(1).Select(e => e.Name).ToList();
        }
        SyncSelection();
        list.SelectionChanged += (_, change) =>
        {
            if (lists[index] != list || !list.IsAttachedToVisualTree()) return;
            SyncSelection();
            Active(index);
            foreach (var e in change.AddedItems.OfType<Entry>().Where(e => e.Folder)) Measure(e);
        };
        list.AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (State.Active != index) Active(index);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        list.Tapped += (_, args) =>
        {
            if ((args.Source as Control)?.DataContext is Entry { Folder: true } e && list.SelectedItems!.Contains(e))
                Measure(e);
        };
        list.DoubleTapped += (_, args) =>
        {
            if (!touchSelect[index] && args.KeyModifiers == KeyModifiers.None && list.SelectedItems?.Count == 1) Guard(Open);
        };
        if (selected != null) Dispatcher.UIThread.Post(() =>
        {
            if (lists[index] == list && list.IsLoaded) list.ScrollIntoView(selected);
        }, DispatcherPriority.Loaded);
        Control content = list;
        if (items.Count == 0)
        {
            var empty = Label(error ?? (pane.Filter == "" ? "Папка пуста" : "Совпадений нет"), 14, Muted, wrap: true);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            content = Pad(empty, 12, 8, 12, 8);
        }
        string filter = pane.Filter == "" ? "" : $"  ·  «{pane.Filter}»";
        string summary = touchSelect[index] ? "Выбор касанием · ••• для выхода" : $"{items.Count} объектов{filter}";
        var order = Label(SortNames[(int)pane.Sort] + (pane.Descending ? " ↓" : " ↑"), 12, Muted, true);
        var footer = Row("*,Auto", Label(summary, 12, Muted), order);
        var panel = Column("Auto,Auto,*,Auto", Pad(header, 6, 6, 6, 4), Titles(pane, index), content, Pad(footer, 12, 4, 12, 6));
        var frame = frames[index] = Box(panel, 0);
        frame.BorderThickness = new Thickness(2);
        frame.BorderBrush = active ? Accent : Edge;
        return frame;
    }

    private Control Titles(Pane p, int index)
    {
        if (Compact || p.View == ViewMode.Brief) return new Border { Height = 1, Background = Edge };
        Control Title(SortBy sort)
        {
            var t = Label(SortNames[(int)sort] + (p.Sort != sort ? "" : p.Descending ? " ↓" : " ↑"), 12, Muted, true);
            t.PointerPressed += (_, _) => { State.Active = index; Sort(sort); };
            return t;
        }
        return Pad(Row("*,80,118,54", Title(SortBy.Name), Title(SortBy.Size), Title(SortBy.Date), Title(SortBy.Type)), 14, 7, 28, 7);
    }

    private void CancelScans()
    {
        scans.Cancel();
        scans.Dispose();
        scans = new();
        measuring.Clear();
    }

    private void DisplaySize(string path, string value)
    {
        sizes[path] = value;
        // Виртуализированные строки создаются заново при прокрутке и читают sizes.
        foreach (var list in lists)
            foreach (var label in list.GetVisualDescendants().OfType<TextBlock>())
                if (label.Tag is Entry e && e.FullPath == path) label.Text = value;
    }

    private async void Measure(Entry entry, bool report = false)
    {
        var path = entry.FullPath;
        if (!measuring.Add(path)) return;
        var token = scans.Token;
        DisplaySize(path, "…");
        try
        {
            await sizeWorkers.WaitAsync(token);
            long bytes;
            try { bytes = await Task.Run(() => files.Size(path, token), token); }
            finally { sizeWorkers.Release(); }
            if (token.IsCancellationRequested) return;
            DisplaySize(path, Entry.Format(bytes));
            if ((report || Current.View == ViewMode.Brief) && !busy && Current.Additional.Count == 0 &&
                Current.Selected == entry.Name && Current.DirectoryPath == Path.GetDirectoryName(path))
                ShowStatus($"{entry.Name} · {Entry.Format(bytes)} ({bytes:N0} Б)");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested) return;
            DisplaySize(path, "Ошибка");
            if (!busy) ShowStatus($"{entry.Name} · {ex.Message}");
        }
        finally { if (!token.IsCancellationRequested) measuring.Remove(path); }
    }

    private Control ItemRow(Entry e, Pane pane)
    {
        var glyph = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(e.Folder ? "M1,4 Q1,2 3,2 L9,2 L12,5 L21,5 Q23,5 23,7 L23,18 Q23,20 21,20 L3,20 Q1,20 1,18 Z" :
                "M4,1 L14,1 L20,7 L20,21 Q20,23 18,23 L5,23 Q3,23 3,21 L3,3 Q3,1 4,1 Z M14,2 L14,8 L19,8 Z M7,12 H16 V13 H7 Z M7,16 H14 V17 H7 Z"),
            Width = 21,
            Height = 21,
            Stretch = Stretch.Uniform,
            Fill = Paint(e.Folder ? "#EDAB39" : e.Kind switch { "CSV" => "#1F9B7B", "JSON" => "#A678DC", "ZIP" => "#DE7442", _ => "#5F88D9" }),
            VerticalAlignment = VerticalAlignment.Center
        };
        var name = Label(e.Name, 14, bold: e.Folder);
        string size = sizes.GetValueOrDefault(e.FullPath, e.SizeText);
        var length = Label(size, Compact ? 11 : 13, Muted);
        if (e.Folder) length.Tag = e;
        Control data = name;
        if (pane.View == ViewMode.Details)
        {
            data = Compact ? Stack(1, name, Row("Auto,Auto,*", Label(e.Kind + "  ·  ", 11, Muted), length,
                    Label($"  ·  {e.Modified:dd.MM.yy HH:mm}", 11, Muted)))
                : Row("*,80,118,54", name, length, Label(e.Modified.ToString("dd.MM.yy HH:mm"), 12, Muted), Label(e.Kind, 12, Muted));
        }
        var row = Row("Auto,*,16", Pad(glyph, 0, 0, 10), data, Label(State.Favorites.Contains(e.FullPath) ? "★" : "", 14, Paint("#D99017")));
        row.MinHeight = Compact && pane.View == ViewMode.Details ? 37 : 30;
        ToolTip.SetTip(row, e.FullPath);
        return row;
    }
}
