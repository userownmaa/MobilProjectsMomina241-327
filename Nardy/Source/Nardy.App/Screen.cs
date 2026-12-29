using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Nardy.App;
 
public abstract class Screen : UserControl
{
    protected static IBrush Paint(string hex) => Brush.Parse(hex);
    protected abstract bool Dark { get; }
    protected abstract IBrush Accent { get; }
    protected IBrush Ink => Paint(Dark ? "#EFF5FA" : "#18283C");
    protected IBrush Muted => Paint(Dark ? "#B1BDCC" : "#596B80");
    protected IBrush Card => Paint(Dark ? "#1E2A3A" : "#FFFFFF");
    protected IBrush Soft => Paint(Dark ? "#2B3A4E" : "#EDF2F8");
    protected IBrush Edge => Paint(Dark ? "#3C4C60" : "#DCE4EE");
    protected readonly Grid Body = new();
    private readonly Border shade = new() { Background = Paint("#92132132"), Padding = new Thickness(14), IsVisible = false };
    protected bool IsModal => shade.IsVisible;
    protected bool Narrow => Bounds.Width is > 0 and < 690;
    protected event Action? Dismissed;
    protected event Action? DialogOpened;
    private bool canClose;

    protected Screen()
    {
        Focusable = true;
        Content = new Grid { Children = { Body, shade } };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && IsModal && canClose) { CloseDialog(); e.Handled = true; }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    protected void ApplyTheme()
    {
        Application.Current!.RequestedThemeVariant = Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Background = Paint(Dark ? "#111C2B" : "#F2F5F9");
    }

    protected TextBlock Label(string text, double size = 14, IBrush? color = null, bool bold = false, bool wrap = false) => new()
    {
        Text = text,
        Foreground = color ?? Ink,
        FontSize = size,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis
    };

    protected Button Btn(string title, Action run, bool main = false, string? tip = null)
    {
        var b = new Button
        {
            Content = title,
            FontSize = 14,
            MinHeight = 40,
            Padding = new Thickness(12, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = main ? Accent : Soft,
            Foreground = main ? Brushes.White : Ink,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(0)
        };
        if (tip != null) ToolTip.SetTip(b, tip);
        b.Click += (_, _) => Guard(run);
        return b;
    }

    protected virtual void Guard(Action run)
    {
        try { run(); }
        catch (Exception ex) { Notice("Не удалось выполнить", ex.Message); }
    }

    protected static Grid ArrangeGrid(string rows, string columns, params (Control Item, int Row, int Col)[] cells)
    {
        var g = new Grid { RowDefinitions = new RowDefinitions(rows), ColumnDefinitions = new ColumnDefinitions(columns) };
        foreach (var (item, r, c) in cells)
        {
            Grid.SetRow(item, r);
            Grid.SetColumn(item, c);
            g.Children.Add(item);
        }
        return g;
    }

    protected static Grid Row(string columns, params Control[] children) =>
        ArrangeGrid("*", columns, children.Select((c, i) => (c, 0, i)).ToArray());
    protected static Grid Column(string rows, params Control[] children) =>
        ArrangeGrid(rows, "*", children.Select((c, i) => (c, i, 0)).ToArray());

    protected static StackPanel Stack(double gap, params Control[] items)
    {
        var stack = new StackPanel { Spacing = gap };
        foreach (var item in items) stack.Children.Add(item);
        return stack;
    }

    protected static T Pad<T>(T c, double l, double t = 0, double r = 0, double b = 0) where T : Control
    {
        c.Margin = new Thickness(l, t, r, b);
        return c;
    }

    protected Border Box(Control c, double padding = 12, IBrush? color = null, double radius = 14) => new()
    {
        Child = c,
        Background = color ?? Card,
        Padding = new Thickness(padding),
        CornerRadius = new CornerRadius(radius)
    };

    protected void CloseDialog()
    {
        shade.IsVisible = false;
        shade.Child = null;
        Body.IsEnabled = true;
        Focus();
        Dismissed?.Invoke();
    }

    protected void Dialog(string title, Control content, double width = 460, bool closable = true)
    {
        canClose = closable;
        DialogOpened?.Invoke();
        var close = Btn("×", CloseDialog, tip: "Закрыть");
        close.FontSize = 20;
        close.IsVisible = closable;
        var header = Row("*,Auto", Label(title, 19, bold: true), close);
        var scroll = new ScrollViewer { Content = content };
        var card = Box(Column("Auto,*", Pad(header, 0, 0, 0, 14), scroll), 18);
        card.MaxWidth = width;
        card.VerticalAlignment = VerticalAlignment.Center;
        card.HorizontalAlignment = HorizontalAlignment.Stretch;
        shade.Child = card;
        shade.IsVisible = true;
        Body.IsEnabled = false;
        if (closable) close.Focus();
    }

    protected void Notice(string title, string message) => Dialog(title, Label(message, 15, wrap: true), 560);

    protected void Confirm(string text, string verb, Action confirmed)
    {
        Dialog("Подтверждение", Stack(18, Label(text, 15, wrap: true),
            Row("*,*", Pad(Btn("Отмена", CloseDialog), 0, 0, 4), Pad(Btn(verb, () =>
            {
                CloseDialog();
                confirmed();
            }, true), 4))));
    }
}
