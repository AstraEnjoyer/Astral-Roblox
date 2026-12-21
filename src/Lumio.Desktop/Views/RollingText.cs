using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

/// <summary>Keep the bound text, measurement and accessibility native. Only animate the ink.</summary>
public sealed class RollingText : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    public static readonly StyledProperty<Scrubber?> SliderProperty =
        AvaloniaProperty.Register<RollingText, Scrubber?>(nameof(Slider));
    public Scrubber? Slider { get => GetValue(SliderProperty); set => SetValue(SliderProperty, value); }

    private string? _shown, _target;
    private double _value, _targetValue;
    private TextLayout? _previous;
    private long _start;
    private bool _queued;
    private double _duration;
    private Roll? _roll;

    private void Stop()
    {
        _previous?.Dispose();
        _previous = null;
        _roll = null;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Stop();
        _shown = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void Tick(TimeSpan time)
    {
        _queued = false;
        if (!IsEffectivelyVisible || !IsLoaded)
        {
            Stop();
            _shown = null;
        }
        else if (_previous != null) InvalidateVisual();
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        var root = TopLevel.GetTopLevel(this);
        var model = root?.DataContext as MainViewModel;
        var text = Text ?? "";
        var value = Slider?.Value ?? 0;
        var elapsed = Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
        if (root == null || model?.ReducedMotion == true || TextLayout.TextLines.Count != 1 ||
            TextLayout.TextLines[0].HasCollapsed || text.Length == 0)
        {
            Stop();
        }
        else if (_shown is { Length: > 0 } old && _target != text)
        {
            // Coalesce intermediate drag samples without restarting on every pointer move.
            bool burst = _previous != null && elapsed < 80;
            if (!burst)
            {
                if (_previous != null && _target != null)
                {
                    _shown = old = _target;
                    _value = _targetValue;
                }
                Stop();
                _start = Stopwatch.GetTimestamp();
                _duration = elapsed < 260 ? 105 : 255;
                _previous = new TextLayout(old, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch),
                    FontSize, Foreground, letterSpacing: LetterSpacing);
                elapsed = 0;
            }
            else _duration = 95;
            _roll = Roll.Between(old, text, value.CompareTo(_value), Slider != null);
            if (_roll == null) Stop();
        }

        _target = text;
        _targetValue = value;
        if (_previous == null || _roll == null || elapsed >= _duration || root == null)
        {
            Stop();
            _shown = text;
            _value = value;
            base.RenderTextLayout(context, origin);
            return;
        }

        // Smooth acceleration and braking, with peak speed just before halfway.
        double t = elapsed / _duration, u = 1 - t;
        double progress = t * t * (3 - 2 * t + 2 * u * u);
        double velocity = 2 * t * u * (5 - 4 * t);
        double blur = velocity * FontSize * .066 * (model?.MotionBlur ?? 50) / 100;
        using (context.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y)))
            DrawRoll(context, _previous, _roll, progress, blur);
        if (!_queued)
        {
            _queued = true;
            root.RequestAnimationFrame(Tick);
        }
    }

    private void DrawRoll(DrawingContext context, TextLayout old, Roll roll, double progress, double blur)
    {
        var height = TextLayout.Height;
        double travel = roll.Direction * height;
        if (roll.Whole)
        {
            using var clip = context.PushClip(new Rect(0, 0, Bounds.Width, height));
            var x = TextAlignment == TextAlignment.Right ? Bounds.Width - old.Width : 0;
            Slide(old, x, -progress * travel);
            Slide(TextLayout, 0, (1 - progress) * travel);
            return;
        }

        double left = 0;
        foreach (var (before, after) in roll.Cells)
        {
            var cell = TextLayout.HitTestTextPosition(after);
            Stationary(cell.Left);
            using var clip = context.PushClip(cell);
            if (before >= 0)
                Slide(old, cell.Left - old.HitTestTextPosition(before).Left, -progress * travel);
            Slide(TextLayout, 0, (1 - progress) * travel);
            left = cell.Right;
        }
        Stationary(Bounds.Width);

        void Stationary(double end)
        {
            if (end <= left) return;
            using var clip = context.PushClip(new Rect(left, 0, end - left, height));
            TextLayout.Draw(context, default);
        }

        void Slide(TextLayout layout, double x, double y)
        {
            if (blur > .25)
            {
                using var trail = context.PushOpacity(.14);
                layout.Draw(context, new Point(x, y - blur / 2));
                layout.Draw(context, new Point(x, y + blur / 2));
                layout.Draw(context, new Point(x, y - blur));
                layout.Draw(context, new Point(x, y + blur));
            }
            using var opacity = context.PushOpacity(blur > .25 ? .77 : 1);
            layout.Draw(context, new Point(x, y));
        }
    }

    // Pair digits from the right within each number so carries don't move separators or units.
    internal sealed record Roll(int Direction, bool Whole, List<(int Before, int After)> Cells)
    {
        private static readonly Regex Numbers = new(@"[0-9]+(?:[,.'’\u202F\u00A0][0-9]{3}\b)*",
            RegexOptions.CultureInvariant);

        public static Roll? Between(string old, string text, int direction, bool slider)
        {
            if (Numbers.Replace(old, "#") != Numbers.Replace(text, "#"))
                return slider ? new Roll(direction == 0 ? 1 : direction, true, []) : null;

            var a = Numbers.Matches(old);
            var b = Numbers.Matches(text);
            if (a.Count != b.Count) return null;
            List<(int, int)> cells = [];
            for (int i = 0; i < b.Count; i++)
            {
                var previous = Digits(a[i]);
                var current = Digits(b[i]);
                if (direction == 0) direction = current.Length.CompareTo(previous.Length);
                for (int j = 0; j < current.Length; j++)
                {
                    int k = j + previous.Length - current.Length;
                    int before = k < 0 ? -1 : previous[k];
                    int after = current[j];
                    if (before >= 0 && old[before] == text[after]) continue;
                    if (direction == 0) direction = Math.Sign(text[after].CompareTo(old[before]));
                    cells.Add((before, after));
                }
            }
            return cells.Count == 0 ? null : new Roll(direction, false, cells);

            static int[] Digits(Match match) => Enumerable.Range(match.Index, match.Length)
                .Where(index => char.IsAsciiDigit(match.ValueSpan[index - match.Index])).ToArray();
        }
    }
}
