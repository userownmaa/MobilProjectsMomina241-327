using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nardy.Core;

namespace Nardy.App;

internal sealed record Lift(int From, int Stack, Side Side, long Started);

internal sealed class Board(Game game, int? selected, Action<int> tap, Lift? lift) : Control
{
    private static IBrush ColorOf(string s) => Brush.Parse(s);
    private static readonly IBrush Ivory = ColorOf("#FFF3D8"), Night = ColorOf("#192937"),
        Gold = ColorOf("#FFCD75"), Green = ColorOf("#105953"), Bright = ColorOf("#71FFBF");
    private static readonly Typeface Face = new(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter"), FontStyle.Normal, FontWeight.SemiBold);
    private static void Caption(DrawingContext dc, string label, Point center, double size, IBrush ink)
    {
        var t = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, ink);
        dc.DrawText(t, new Point(center.X - t.Width / 2, center.Y - t.Height / 2));
    }

    private double Tray => Math.Clamp(Bounds.Width * .076, 27, 62);
    private double W => Bounds.Width - Tray;
    private double TrayX => W + Tray * .55;
    private double H => Bounds.Height;
    private double Pitch => W / 13.45;
    private double Rim => Math.Clamp(H * .057, 15, 25);
    private double X(int col) => Pitch * (.75 + col + (col >= 6 ? .95 : 0));
    private double Radius => Math.Max(1, Math.Min(Pitch * .432, (H * .41 - Rim) / 10));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var at = e.GetPosition(this);
        if (at.X >= W)
        {
            bool white = game.Current.Turn == Side.White;
            if ((at.Y >= H / 2) == white && selected != null &&
                game.Choices.Any(m => m.From == selected && m.To == Move.Off)) tap(Move.Off);
        }
        else if (Math.Abs(at.X - W / 2) <= Pitch * .48) tap(Move.Bar);
        else
        {
            int col = Enumerable.Range(0, 12).MinBy(c => Math.Abs(X(c) - at.X));
            tap(at.Y < H / 2 ? col + 12 : 11 - col);
        }
        e.Handled = true;
    }

    public override void Render(DrawingContext dc)
    {
        if (W < 20 || H < 55) return;
        var p = game.Current;
        dc.DrawRectangle(ColorOf("#103F40"), null, new Rect(0, 0, W, H), 16, 16);
        dc.DrawRectangle(Green, null, new Rect(Pitch * .22, Rim, W - Pitch * .44, H - Rim * 2), 5, 5);
        dc.DrawRectangle(ColorOf("#133F41"), null, new Rect(W * .5 - Pitch * .46, 0, Pitch * .92, H));
        var tip = H * .402;
        int? from = selected ?? (p.Bar[(int)p.Turn] > 0 ? Move.Bar : null);
        for (int i = 0; i < 24; i++)
        {
            bool top = i >= 12;
            double x = X(top ? i - 12 : 11 - i), y = top ? Rim : H - Rim, sign = top ? 1 : -1;
            var triangle = new StreamGeometry();
            using (var ctx = triangle.Open())
            {
                ctx.BeginFigure(new Point(x - Pitch * .465, y), true);
                ctx.LineTo(new Point(x, top ? tip : H - tip));
                ctx.LineTo(new Point(x + Pitch * .465, y));
                ctx.EndFigure(true);
            }
            bool canTake = !p.RobotTurn && game.Choices.Any(m => m.From == i);
            bool canPlace = !p.RobotTurn && game.Choices.Any(m => m.From == from && m.To == i);
            var fill = canPlace ? Bright : ColorOf(i % 2 == 0 ? "#66A599" : "#DBA362");
            dc.DrawGeometry(fill, null, triangle);
            Caption(dc, (i + 1).ToString(), new Point(x, top ? Rim * .5 : H - Rim * .5),
                Math.Clamp(Rim * .62, 9.5, 14), canTake ? Gold : ColorOf("#C9E2D9"));
            int count = Math.Abs(p.Board[i]);
            for (int n = 0; n < Math.Min(count, 5); n++)
            {
                bool last = n == Math.Min(count, 5) - 1;
                Checker(dc, new Point(x, y + sign * (Radius * (1.17 + n * 1.99))), Radius,
                    p.Board[i] > 0, last && count > 5 ? count : 0, last && canTake && from == null,
                    last && from == i);
            }
            if (canPlace)
            {
                var point = new Point(x, top ? tip + Radius * .27 : H - tip - Radius * .27);
                dc.DrawEllipse(Bright, new Pen(Green, 1), point, Radius * .42, Radius * .42);
            }
        }
        for (int s = 0; s <= 1; s++)
            if (p.Bar[s] > 0)
                Checker(dc, new Point(W / 2, H * (s == 0 ? .7 : .3)), Radius, s == 0,
                    p.Bar[s], false, from == Move.Bar && s == (int)p.Turn);

        double side = Math.Min(H * .115, W * .105);
        if (p.Roll.Length == 0)
        {
            Caption(dc, "Н А Р Д Ы", new Point(W / 2, H / 2), Math.Min(18, side * .42), ColorOf("#B6E0C8"));
        }
        else
        {
            var dice = p.Roll[0] == p.Roll[1] ? p.Roll.Concat(p.Roll).ToArray() : p.Roll;
            var remaining = p.Dice.ToList();
            for (int i = 0; i < dice.Length; i++)
            {
                double x = W * .5 + (i - (dice.Length - 1) * .5) * side * 1.24;
                using var opacity = dc.PushOpacity(remaining.Remove(dice[i]) ? 1 : .38);
                Die(dc, new Point(x, H * .5), side, dice[i], p.Turn == Side.White);
            }
        }
        DrawTrays(dc, p);
    }

    // Два лотка за правой кромкой доски. Для каждой шашки есть отдельный паз.
    private void DrawTrays(DrawingContext dc, Position p)
    {
        double width = Tray * .89;
        double height = H * .49;
        double step = (height - Rim * 1.65) / 15;
        double slot = width * .73;
        double At(bool white, int i)
        {
            var distance = Rim * 1.24 + (i + .5) * step;
            return white ? H - distance : distance;
        }
        double t = lift == null ? 1 : Math.Clamp((Environment.TickCount64 - lift.Started) / 340d, 0, 1);
        for (int s = 0; s < 2; s++)
        {
            bool white = s == 0;
            bool available = !p.RobotTurn && (int)p.Turn == s && selected != null &&
                game.Choices.Any(m => m.From == selected && m.To == Move.Off);
            double y = white ? H - height : 0;
            dc.DrawRectangle(ColorOf("#103F40"), available ? new Pen(Bright, 2) : null,
                new Rect(TrayX - width / 2, y + 1, width - 1, height - 2), 9, 9);
            int count = p.Off[s];
            Caption(dc, count.ToString(), new Point(TrayX, white ? H - Rim * .62 : Rim * .62),
                Math.Min(Rim * .8, width * .45), available ? Bright : Ivory);
            for (int i = 0; i < 15; i++)
            {
                double cy = At(white, i);
                double h = step * .78;
                var rect = new Rect(TrayX - slot / 2, cy - h / 2, slot, h);
                bool flying = t < 1 && lift?.Side == (Side)s && i == count - 1;
                if (i >= count || flying)
                {
                    dc.DrawRectangle(available && i == count ? Bright : ColorOf("#0B3135"), null, rect, h * .38, h * .38);
                    continue;
                }
                dc.DrawRectangle(white ? Ivory : Night, new Pen(ColorOf(white ? "#C9A96E" : "#7C97A0"), .9),
                    rect, h * .38, h * .38);
                dc.DrawLine(new Pen(ColorOf(white ? "#DDC89F" : "#42576A"), .8),
                    new Point(TrayX - slot * .36, cy), new Point(TrayX + slot * .36, cy));
            }
        }
        if (t >= 1 || lift == null) return;
        bool top = lift.From >= 12;
        double x0 = X(top ? lift.From - 12 : 11 - lift.From);
        double edge = Rim + Radius * (1.17 + (Math.Min(5, lift.Stack) - 1) * 1.99);
        double y0 = top ? edge : H - edge;
        bool light = lift.Side == Side.White;
        double dest = At(light, p.Off[(int)lift.Side] - 1);
        double u = t * t * (3 - 2 * t);
        double arc = Math.Sin(Math.PI * u);
        var center = new Point(x0 + (TrayX - x0) * u, y0 + (dest - y0) * u + (top ? 1 : -1) * arc * H * .055);
        Checker(dc, center, Radius * (1 - .25 * u + .12 * arc), light, 0, false, false);
    }

    private static void Checker(DrawingContext dc, Point center, double r, bool white, int count, bool source, bool selected)
    {
        dc.DrawEllipse(ColorOf("#67111B21"), null, center + new Vector(0, r * .15), r, r);
        dc.DrawEllipse(white ? Ivory : Night, new Pen(selected ? Bright : source ? Gold :
            ColorOf(white ? "#C6AE81" : "#091922"), selected ? 3 : source ? 2 : 1), center, r * .96, r * .96);
        dc.DrawEllipse(null, new Pen(ColorOf(white ? "#DDC89F" : "#475968"), 1.1), center, r * .74, r * .74);
        if (count > 0) Caption(dc, count.ToString(), center, Math.Max(10, r * .98), white ? Night : Ivory);
    }

    private static void Die(DrawingContext dc, Point c, double side, int value, bool white)
    {
        var rect = new Rect(c.X - side / 2, c.Y - side / 2, side, side);
        dc.DrawRectangle(white ? Ivory : Night, new Pen(ColorOf("#8CC0AF"), 1), rect, side * .19, side * .19);
        void Dot(int x, int y) => dc.DrawEllipse(white ? Night : Ivory, null,
            c + new Vector(side * x * .26, side * y * .26), side * .084, side * .084);
        if (value % 2 == 1) Dot(0, 0);
        if (value >= 2) { Dot(-1, 1); Dot(1, -1); }
        if (value >= 4) { Dot(-1, -1); Dot(1, 1); }
        if (value == 6) { Dot(-1, 0); Dot(1, 0); }
    }
}
