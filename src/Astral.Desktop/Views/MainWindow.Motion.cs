using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Astral.Desktop.Views;

public partial class MainWindow
{
    internal double BlurScale => _model.ReducedMotion ? 0 : _model.MotionBlur / 100;
    internal void Soften(Visual target, double amount)
    {
        double radius = BlurScale * amount;
        if (radius < .08) target.Effect = null;
        else if (target.Effect is BlurEffect blur) blur.Radius = radius;
        else target.Effect = new BlurEffect { Radius = radius };
    }

    // Class handlers also cover cards created later by incremental loading.
    static MainWindow()
    {
        Button.IsPressedProperty.Changed.AddClassHandler<Button>((button, _) =>
        {
            if (GetTopLevel(button) is MainWindow window && button.Name != "ToTop")
                window.MotionPulse(button, 130, 1.6);
        });
        IsPointerOverProperty.Changed.AddClassHandler<Button>((button, _) =>
        {
            if (button.Classes.Contains("game") && GetTopLevel(button) is MainWindow window)
                window.MotionPulse(button, 130, 1.2);
        });
    }

    private readonly Dictionary<Visual, long> _pulses = [];
    private void MotionPulse(Visual target, int duration, double amount)
    {
        if (BlurScale <= 0 || _lifetime.IsCancellationRequested) return;
        var start = _pulses[target] = Stopwatch.GetTimestamp();
        RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (_lifetime.IsCancellationRequested || _pulses.GetValueOrDefault(target) != start) return;
            double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration);
            Soften(target, amount * 4 * t * (1 - t));
            if (t < 1) RequestAnimationFrame(Frame);
            else _pulses.Remove(target);
        }
    }

    internal void FlyIn(Control control, int delay)
    {
        var shift = new TranslateTransform();
        control.RenderTransform = shift;
        long start = Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (control.RenderTransform != shift || _lifetime.IsCancellationRequested) return;
            double t = _model.ReducedMotion || !control.IsEffectivelyVisible ? 1 :
                Math.Clamp((Stopwatch.GetElapsedTime(start).TotalMilliseconds - delay) / 310, 0, 1);
            double rest = Math.Pow(1 - t, 3);
            shift.X = rest * 9;
            shift.Y = rest * 17;
            control.Opacity = 1 - rest;
            Soften(control, rest * 5);
            if (t < 1) RequestAnimationFrame(Frame);
            else control.RenderTransform = null;
        }
    }

    private int _searchVersion, _topVersion;
    private void AnimateSearch(bool open)
    {
        int version = ++_searchVersion;
        double from = Spotlight.IsVisible ? Spotlight.Opacity : 0;
        var shift = new TranslateTransform();
        Spotlight.Sheet.RenderTransform = shift;
        Spotlight.IsVisible = true;
        long start = Stopwatch.GetTimestamp();
        Frame(default);

        void Frame(TimeSpan _)
        {
            if (_lifetime.IsCancellationRequested || version != _searchVersion) return;
            double t = _model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / (open ? 195 : 145));
            double progress = open ? 1 - Math.Pow(1 - t, 3) : t * t;
            double opacity = from + ((open ? 1 : 0) - from) * progress;
            Spotlight.Opacity = opacity;
            shift.Y = 12 * (1 - opacity);
            Soften(Spotlight.Sheet, t == 1 ? 0 : 7 * (1 - opacity));
            if (t < 1) RequestAnimationFrame(Frame);
            else Spotlight.IsVisible = open;
        }
    }

    private void ShowTop(bool show)
    {
        if (show == ToTop.IsVisible) return;
        int version = ++_topVersion;
        ToTop.IsVisible = show;
        if (!show) return;
        var shift = new TranslateTransform();
        ToTop.RenderTransform = shift;
        long start = Stopwatch.GetTimestamp();
        Frame(default);

        void Frame(TimeSpan _)
        {
            if (_lifetime.IsCancellationRequested || version != _topVersion || !ToTop.IsVisible) return;
            double t = _model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 230);
            double rest = Math.Pow(1 - t, 3);
            ToTop.Opacity = 1 - rest;
            shift.Y = 25 * rest;
            Soften(ToTop, 8 * rest);
            if (t < 1) RequestAnimationFrame(Frame);
        }
    }

    // Only replace the visible line during a short move. Avalonia still handles
    // editing, selection, hit testing, scrolling, accessibility and blinking.
    private TextPresenter? _presenter;
    private TextBox? _editor;
    private IBrush? _nativeBrush;
    private Point? _last;
    private bool _caretHidden;
    private int _caretVersion;
    private readonly TranslateTransform _caretOffset = new();

    private void TrackCaret()
    {
        TypingCaret.RenderTransform = _caretOffset;
        AddHandler(GotFocusEvent, (_, args) =>
        {
            StopCaret();
            if (args.Source is not TextBox { PasswordChar: '\0' } box ||
                box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } presenter) return;
            _editor = box;
            _presenter = presenter;
            presenter.CaretBoundsChanged += MoveCaret;
            MoveCaret(null, EventArgs.Empty);
        }, RoutingStrategies.Bubble, true);
        AddHandler(LostFocusEvent, (_, _) => StopCaret(), RoutingStrategies.Bubble, true);
    }

    private void RestoreCaret()
    {
        if (!_caretHidden) return;
        _caretHidden = false;
        TypingCaret.IsVisible = false;
        _presenter?.SetCurrentValue(TextPresenter.CaretBrushProperty, _nativeBrush);
    }

    private void StopCaret()
    {
        ++_caretVersion;
        RestoreCaret();
        if (_presenter != null) _presenter.CaretBoundsChanged -= MoveCaret;
        _presenter = null;
        _editor = null;
        _last = null;
    }

    private void MoveCaret(object? sender, EventArgs args)
    {
        int version = ++_caretVersion;
        // The presenter raises this event before publishing its new index. Hide
        // the native line now so it cannot flash at the destination for a frame.
        if (!_caretHidden && !_model.ReducedMotion && _last != null && _presenter is { } active)
        {
            _nativeBrush = active.CaretBrush;
            active.SetCurrentValue(TextPresenter.CaretBrushProperty, Brushes.Transparent);
            _caretHidden = true;
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (version != _caretVersion || _editor is not { } box || _presenter is not { } presenter) return;
            var layout = presenter.TextLayout;
            var index = presenter.CaretIndex;
            var bounds = layout.HitTestTextPosition(index);
            // Match Avalonia TextPresenter.GetCaretPoints: the last caret sits
            // one pixel inside the line. Overshooting it causes a snap on handoff.
            var line = layout.TextLines[layout.GetLineIndexFromCharacterIndex(index, true)];
            var x = Math.Floor(bounds.X);
            if (bounds.X > 0 && bounds.X >= line.WidthIncludingTrailingWhitespace) x--;
            var target = new Point(x, Math.Floor(bounds.Y));
            // Retarget a running slide from its last drawn position, not its prior goal.
            Point? before = _last;
            _last = target;
            if (!_caretHidden || _model.ReducedMotion || !string.IsNullOrEmpty(presenter.PreeditText) || box.SelectionStart != box.SelectionEnd ||
                before is not { } old || Math.Abs(old.Y - target.Y) > 1 ||
                Math.Abs(old.X - target.X) is < .2 or > 65 || bounds.Height < 1)
            {
                RestoreCaret();
                return;
            }
            TypingCaret.Background = _nativeBrush ?? box.Foreground;
            TypingCaret.Height = bounds.Height;
            TypingCaret.IsVisible = true;
            long start = Stopwatch.GetTimestamp();
            Frame(default);

            void Frame(TimeSpan _)
            {
                if (version != _caretVersion) return;
                double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 96);
                var point = target.WithX(target.X + (old.X - target.X) * Math.Pow(1 - t, 3));
                if (t >= 1 || _model.ReducedMotion || !presenter.IsEffectivelyVisible ||
                    presenter.TranslatePoint(point, box) is not { } local || !new Rect(box.Bounds.Size).Contains(local) ||
                    presenter.TranslatePoint(point, Shell) is not { } at)
                {
                    _last = target;
                    RestoreCaret();
                    return;
                }
                _last = point;
                _caretOffset.X = at.X;
                _caretOffset.Y = at.Y;
                Soften(TypingCaret, 1 - t);
                RequestAnimationFrame(Frame);
            }
        }, DispatcherPriority.Loaded);
    }

    private enum Caption : uint { Minimize = 0xF020, Maximize = 0xF030, Close = 0xF060, Restore = 0xF120 }

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint hwnd, uint message, nuint wParam, nint lParam);

    private void SystemCommand(Caption command)
    {
        const uint WmSysCommand = 0x112;
        if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle
            && PostMessage(handle.Handle, WmSysCommand, (uint)command, 0)) return;
        if (command == Caption.Close) Close();
        else WindowState = command switch
        {
            Caption.Minimize => WindowState.Minimized,
            Caption.Maximize => WindowState.Maximized,
            _ => WindowState.Normal
        };
    }
}
