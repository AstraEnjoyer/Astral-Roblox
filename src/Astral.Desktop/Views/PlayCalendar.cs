using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Astral.Desktop.Views;

// Draw the calendar in a single visual instead of creating hundreds of controls.
public sealed class PlayCalendar : Control
{
    public static readonly StyledProperty<System.Windows.Input.ICommand?> SelectWeekProperty =
        AvaloniaProperty.Register<PlayCalendar, System.Windows.Input.ICommand?>(nameof(SelectWeek));
    public System.Windows.Input.ICommand? SelectWeek { get => GetValue(SelectWeekProperty); set => SetValue(SelectWeekProperty, value); }

    public static readonly StyledProperty<IReadOnlyDictionary<DateOnly, long>?> DaysProperty =
        AvaloniaProperty.Register<PlayCalendar, IReadOnlyDictionary<DateOnly, long>?>(nameof(Days));
    public static readonly StyledProperty<DateOnly> TodayProperty = AvaloniaProperty.Register<PlayCalendar, DateOnly>(nameof(Today));
    public static readonly StyledProperty<IBrush> AccentProperty = AvaloniaProperty.Register<PlayCalendar, IBrush>(nameof(Accent), Brushes.Blue);
    public static readonly StyledProperty<IBrush> EmptyProperty = AvaloniaProperty.Register<PlayCalendar, IBrush>(nameof(Empty), Brushes.Gray);
    public static readonly StyledProperty<IBrush> LabelsProperty = AvaloniaProperty.Register<PlayCalendar, IBrush>(nameof(Labels), Brushes.Gray);
    public IReadOnlyDictionary<DateOnly, long>? Days { get => GetValue(DaysProperty); set => SetValue(DaysProperty, value); }
    public DateOnly Today { get => GetValue(TodayProperty); set => SetValue(TodayProperty, value); }
    public IBrush Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public IBrush Empty { get => GetValue(EmptyProperty); set => SetValue(EmptyProperty, value); }
    public IBrush Labels { get => GetValue(LabelsProperty); set => SetValue(LabelsProperty, value); }

    static PlayCalendar() => AffectsRender<PlayCalendar>(DaysProperty, TodayProperty, AccentProperty, EmptyProperty, LabelsProperty);
    private const int Left = 36, Top = 21, Pitch = 16;
    private int Weeks => Math.Clamp((int)((Bounds.Width - Left) / 13), 1, 53);
    private double Step => (Bounds.Width - Left) / Weeks;
    private DateOnly First => Today.AddDays(-7 * (Weeks - 1) - ((int)Today.DayOfWeek + 6) % 7);

    public override void Render(DrawingContext context)
    {
        if (Today == default || Days == null || Step <= 3) return;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        void Label(string text, double x, double y) => context.DrawText(
            new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Avalonia.Controls.Documents.TextElement.GetFontFamily(this)), 11, Labels), new Point(x, y));
        var first = First;
        for (int row = 0; row < 7; row += 2)
            Label(first.AddDays(row).ToString("ddd"), 0, Top + row * Pitch);
        for (int col = 0; col < Weeks; col++)
        {
            var monday = first.AddDays(col * 7);
            double x = Left + col * Step;
            if (monday.Day <= 7 && x + 32 < Bounds.Width) Label(monday.ToString("MMM"), x, 0);
            for (int row = 0; row < 7; row++)
            {
                var day = monday.AddDays(row);
                if (day > Today) break;
                var seconds = Days.GetValueOrDefault(day);
                var rect = new Rect(x, Top + row * Pitch, Step - 3, Pitch - 3);
                context.DrawRectangle(Empty, null, rect, 3, 3);
                if (seconds > 0)
                {
                    using var layer = context.PushOpacity(seconds switch { < 1800 => .3, < 3600 => .52, < 7200 => .76, _ => 1 });
                    context.DrawRectangle(Accent, null, rect, 3, 3);
                }
                if (day == Today) context.DrawRectangle(null, new Pen(Accent, 1.3), rect, 3, 3);
            }
        }
    }

    private DateOnly? DayAt(Point point)
    {
        if (Today == default || Step <= 3) return null;
        int col = (int)Math.Floor((point.X - Left) / Step), row = (int)Math.Floor((point.Y - Top) / Pitch);
        if (col < 0 || col >= Weeks || row is < 0 or > 6) return null;
        var day = First.AddDays(col * 7 + row);
        return day <= Today ? day : null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && DayAt(e.GetPosition(this)) is { } day)
        {
            SelectWeek?.Execute(day);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        string? tip = null;
        if (Days != null && DayAt(e.GetPosition(this)) is { } day)
        {
            var time = Days.GetValueOrDefault(day);
            tip = $"{day:ddd, MMM d, yyyy} · {time / 3600}h {time / 60 % 60:00}m {time % 60:00}s";
        }
        if (ToolTip.GetTip(this) as string != tip) ToolTip.SetTip(this, tip);
    }
}
