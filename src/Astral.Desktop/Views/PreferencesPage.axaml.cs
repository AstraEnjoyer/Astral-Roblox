using System.Diagnostics;
using Astral.Core;
using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Astral.Desktop.Views;

public partial class PreferencesPage : UserControl
{
    public static readonly StyledProperty<bool> ReduceMotionProperty =
        AvaloniaProperty.Register<PreferencesPage, bool>(nameof(ReduceMotion));
    public bool ReduceMotion { get => GetValue(ReduceMotionProperty); set => SetValue(ReduceMotionProperty, value); }

    private readonly DispatcherTimer _dwell = new() { Interval = TimeSpan.FromSeconds(3) };
    private Section? _displayed;
    private int _index;
    private int _version;
    private bool _sliding;
    private bool _offscreen;

    public PreferencesPage()
    {
        InitializeComponent();
        _dwell.Tick += (_, _) => Advance(1);
        LightPreview.EffectiveViewportChanged += (_, args) =>
        {
            var outside = !args.EffectiveViewport.Intersects(new Rect(LightPreview.Bounds.Size));
            if (outside == _offscreen) return;
            _offscreen = outside;
            Settle();
        };
        Loaded += (_, _) => { ResetPreview(); if (IsVisible) RefreshFonts(); };
        Unloaded += (_, _) => Stop();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                ResetPreview();
                if (IsVisible && IsLoaded) RefreshFonts();
            }
            if (e.Property == ReduceMotionProperty) Settle();
        };
    }

    private void ResetPreview()
    {
        _index = 0;
        Settle();
    }

    private void Stop()
    {
        _version++;
        _dwell.Stop();
        _sliding = false;
    }

    private void Settle()
    {
        Stop();
        Display(_index, 0);
        if (!ReduceMotion && IsLoaded && IsEffectivelyVisible && !_offscreen) _dwell.Start();
    }

    private void Previous(object? sender, RoutedEventArgs args) => Advance(-1);
    private void Next(object? sender, RoutedEventArgs args) => Advance(1);

    private void Advance(int direction)
    {
        if (_sliding) return;
        _dwell.Stop();
        var count = NavigationItem.Pages.Count;
        int next = (_index + direction + count) % count;
        if (ReduceMotion || TopLevel.GetTopLevel(this) is not { } host)
        {
            _index = next;
            Settle();
            return;
        }

        _sliding = true;
        var version = _version;
        var start = Stopwatch.GetTimestamp();
        host.RequestAnimationFrame(Tick);

        void Tick(TimeSpan _)
        {
            if (version != _version) return;
            double t = Stopwatch.GetElapsedTime(start).TotalMilliseconds / 540;
            if (t >= 1)
            {
                _index = next;
                Settle();
                return;
            }
            Display(next, direction * t * t * (3 - 2 * t));
            host.RequestAnimationFrame(Tick);
        }
    }

    private void Display(int next, double offset)
    {
        var pages = NavigationItem.Pages;
        var page = pages[Math.Abs(offset) < .5 ? _index : next];
        if (page != _displayed)
        {
            PreviewTitle.Text = $"Preview · {NavigationItem.Label(page)}";
            _displayed = page;
        }
        LightPreview.SetFrame(_index, next, offset);
        DarkPreview.SetFrame(_index, next, offset);
        SystemPreview.SetFrame(_index, next, offset);
    }

    private MainViewModel Model => (MainViewModel)DataContext!;
    private IStorageProvider Storage => TopLevel.GetTopLevel(this)!.StorageProvider;
    private string[]? _fonts;

    private void RefreshFonts()
    {
        if (DataContext is not MainViewModel) return;
        _fonts ??= ["Inter (default)", ..FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order()];
        Fonts.SelectionChanged -= ChangeFont;
        Fonts.ItemsSource = _fonts;
        Fonts.SelectedIndex = Math.Max(0, Array.IndexOf(_fonts, Model.Tools.Font));
        Fonts.SelectionChanged += ChangeFont;
    }

    private void ChangeFont(object? sender, SelectionChangedEventArgs args)
    {
        var tools = Model.Tools;
        if (Fonts.SelectedIndex >= 0) Model.SetStyle(Fonts.SelectedIndex == 0 ? "" : _fonts![Fonts.SelectedIndex],
            tools.Shade, tools.UseWallpaper, tools.Gradient, false);
    }

    private void SetBackground(object? sender, RoutedEventArgs e)
    {
        var tag = ((Button)sender!).Tag as string;
        Model.SetStyle(Model.Tools.Font, Model.Tools.Shade, false, tag == "gradient", false);
        Model.Artwork = true;
    }

    private async void ChooseWallpaper(object? sender, RoutedEventArgs e)
    {
        await Model.ToolAction(async () =>
        {
            var selected = await Storage.OpenFilePickerAsync(new()
            {
                Title = "Choose wallpaper",
                FileTypeFilter = [new("Images") { Patterns = ["*.jpg", "*.jpeg", "*.png"] }]
            });
            if (selected.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
            var wallpaper = Model.Wallpaper;
            await Task.Run(() =>
            {
                using var bytes = new MemoryStream(AssetLibrary.ReadAsset(path));
                using var codec = SkiaSharp.SKCodec.Create(bytes);
                if (codec == null || codec.Info.Width * (long)codec.Info.Height > 24_000_000)
                    throw new InvalidDataException("Choose a PNG or JPEG up to 24 megapixels.");
                using var bitmap = SkiaSharp.SKBitmap.Decode(codec) ?? throw new InvalidDataException("Invalid wallpaper.");
                using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 95);
                Directory.CreateDirectory(Path.GetDirectoryName(wallpaper)!);
                File.WriteAllBytes(wallpaper, png.ToArray());
            });
            Model.SetStyle(Model.Tools.Font, Model.Tools.Shade, true, false);
        });
    }
}
