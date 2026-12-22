using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

internal sealed class CaretAnimator(MainWindow window, MainViewModel model)
{
    // Only replace the visible line during a short move. Avalonia still handles
    // editing, selection, hit testing, scrolling, accessibility and blinking.
    private TextPresenter? _presenter;
    private TextBox? _editor;
    private IBrush? _nativeBrush;
    private Point? _last;
    private bool _caretHidden;
    private int _caretVersion;
    private readonly TranslateTransform _caretOffset = new();

    internal void Attach()
    {
        window.TypingCaret.RenderTransform = _caretOffset;
        window.AddHandler(InputElement.GotFocusEvent, (_, args) =>
        {
            Stop();
            if (args.Source is not TextBox { PasswordChar: '\0' } box ||
                box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } presenter) return;
            _editor = box;
            _presenter = presenter;
            presenter.CaretBoundsChanged += MoveCaret;
            MoveCaret(null, EventArgs.Empty);
        }, RoutingStrategies.Bubble, true);
        window.AddHandler(InputElement.LostFocusEvent, (_, _) => Stop(), RoutingStrategies.Bubble, true);
    }

    private void RestoreCaret()
    {
        if (!_caretHidden) return;
        _caretHidden = false;
        window.TypingCaret.IsVisible = false;
        _presenter?.SetCurrentValue(TextPresenter.CaretBrushProperty, _nativeBrush);
    }

    internal void Stop()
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
        if (!_caretHidden && !model.ReducedMotion && _last != null && _presenter is { } active)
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
            if (!_caretHidden || model.ReducedMotion || !string.IsNullOrEmpty(presenter.PreeditText) || box.SelectionStart != box.SelectionEnd ||
                before is not { } old || Math.Abs(old.Y - target.Y) > 1 ||
                Math.Abs(old.X - target.X) is < .2 or > 65 || bounds.Height < 1)
            {
                RestoreCaret();
                return;
            }
            window.TypingCaret.Background = _nativeBrush ?? box.Foreground;
            window.TypingCaret.Height = bounds.Height;
            window.TypingCaret.IsVisible = true;
            long start = Stopwatch.GetTimestamp();
            Frame(default);

            void Frame(TimeSpan _)
            {
                if (version != _caretVersion) return;
                double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 96);
                var point = target.WithX(target.X + (old.X - target.X) * Math.Pow(1 - t, 3));
                if (t >= 1 || model.ReducedMotion || !presenter.IsEffectivelyVisible ||
                    presenter.TranslatePoint(point, box) is not { } local || !new Rect(box.Bounds.Size).Contains(local) ||
                    presenter.TranslatePoint(point, window.Shell) is not { } at)
                {
                    _last = target;
                    RestoreCaret();
                    return;
                }
                _last = point;
                _caretOffset.X = at.X;
                _caretOffset.Y = at.Y;
                window.Motion.Soften(window.TypingCaret, 1 - t);
                window.RequestAnimationFrame(Frame);
            }
        }, DispatcherPriority.Loaded);
    }
}
