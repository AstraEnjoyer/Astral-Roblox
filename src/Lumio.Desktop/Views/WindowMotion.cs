using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

internal sealed class WindowMotion(MainWindow window, MainViewModel model)
{
    internal double BlurScale => model.ReducedMotion ? 0 : model.MotionBlur / 100;
    internal void Soften(Visual target, double amount)
    {
        double radius = BlurScale * amount;
        if (radius < .08) target.Effect = null;
        else if (target.Effect is BlurEffect blur) blur.Radius = radius;
        else target.Effect = new BlurEffect { Radius = radius };
    }

    private readonly Dictionary<Visual, long> _pulses = [];
    internal void Pulse(Visual target, int duration, double amount)
    {
        if (BlurScale <= 0 || window.Lifetime.IsCancellationRequested) return;
        var start = _pulses[target] = Stopwatch.GetTimestamp();
        window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (window.Lifetime.IsCancellationRequested || _pulses.GetValueOrDefault(target) != start) return;
            double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration);
            Soften(target, amount * 4 * t * (1 - t));
            if (t < 1) window.RequestAnimationFrame(Frame);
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
            if (control.RenderTransform != shift || window.Lifetime.IsCancellationRequested) return;
            double t = model.ReducedMotion || !control.IsEffectivelyVisible ? 1 :
                Math.Clamp((Stopwatch.GetElapsedTime(start).TotalMilliseconds - delay) / 310, 0, 1);
            double rest = Math.Pow(1 - t, 3);
            shift.X = rest * 9;
            shift.Y = rest * 17;
            control.Opacity = 1 - rest;
            Soften(control, rest * 5);
            if (t < 1) window.RequestAnimationFrame(Frame);
            else control.RenderTransform = null;
        }
    }

    private int _searchVersion, _topVersion;
    internal void AnimateSearch(bool open)
    {
        int version = ++_searchVersion;
        double from = window.Spotlight.IsVisible ? window.Spotlight.Opacity : 0;
        var shift = new TranslateTransform();
        window.Spotlight.Sheet.RenderTransform = shift;
        window.Spotlight.IsVisible = true;
        long start = Stopwatch.GetTimestamp();
        Frame(default);

        void Frame(TimeSpan _)
        {
            if (window.Lifetime.IsCancellationRequested || version != _searchVersion) return;
            double t = model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / (open ? 195 : 145));
            double progress = open ? 1 - Math.Pow(1 - t, 3) : t * t;
            double opacity = from + ((open ? 1 : 0) - from) * progress;
            window.Spotlight.Opacity = opacity;
            shift.Y = 12 * (1 - opacity);
            Soften(window.Spotlight.Sheet, t == 1 ? 0 : 7 * (1 - opacity));
            if (t < 1) window.RequestAnimationFrame(Frame);
            else window.Spotlight.IsVisible = open;
        }
    }

    internal void ShowTop(bool show)
    {
        if (show == window.ToTop.IsVisible) return;
        int version = ++_topVersion;
        window.ToTop.IsVisible = show;
        if (!show) return;
        var shift = new TranslateTransform();
        window.ToTop.RenderTransform = shift;
        long start = Stopwatch.GetTimestamp();
        Frame(default);

        void Frame(TimeSpan _)
        {
            if (window.Lifetime.IsCancellationRequested || version != _topVersion || !window.ToTop.IsVisible) return;
            double t = model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 230);
            double rest = Math.Pow(1 - t, 3);
            window.ToTop.Opacity = 1 - rest;
            shift.Y = 25 * rest;
            Soften(window.ToTop, 8 * rest);
            if (t < 1) window.RequestAnimationFrame(Frame);
        }
    }
}
