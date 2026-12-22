using Lumio.Core;
using Lumio.Desktop;
using Lumio.Desktop.ViewModels;
using Lumio.Desktop.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

[assembly: AvaloniaTestApplication(typeof(Lumio.Tests.TestApp))]

namespace Lumio.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class WindowTests : Fixture
{
    [Theory]
    [InlineData("12h 59m 59s", "13h 00m 00s", 1, "1,4,5,8,9")]
    [InlineData("129 FPS", "130 FPS", 1, "1,2")]
    [InlineData("1,000 playing", "999 playing", -1, "0,1,2")]
    [InlineData("999", "1,000", 1, "0,2,3,4")]
    [InlineData("47%", "42%", -1, "1")]
    [InlineData("2× MSAA", "4× MSAA", 1, "0")]
    public void RollingDigitsLeaveUnchangedColumnsAlone(string before, string after, int direction, string indices)
    {
        var roll = RollingText.Roll.Between(before, after, 0, false);
        Assert.NotNull(roll);
        Assert.Equal(direction, roll.Direction);
        Assert.Equal(indices, string.Join(",", roll.Cells.Select(cell => cell.After)));
        Assert.False(roll.Whole);
    }

    [Fact]
    public void LabelChangesOnlyRollForSliderReadouts()
    {
        Assert.Null(RollingText.Roll.Between("Waiting", "10 players", 0, false));
        Assert.True(RollingText.Roll.Between("High", "Medium", -1, true)?.Whole);
    }

    [AvaloniaFact]
    public async Task RollingReadoutsKeepLatestTextDuringCarriesAndFastDrags()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, MotionBlur = 100 };
        var timer = new RollingText { Text = "12h 59m 59s", FontSize = 42, Foreground = Brushes.White };
        var slider = new Scrubber { Maximum = 1000, Value = 129 };
        var fps = new RollingText { Text = "129", Slider = slider, TextAlignment = TextAlignment.Right,
            Foreground = Brushes.White, FontSize = 36 };
        var window = new Window { DataContext = model, Width = 340, Height = 160, Background = Brushes.Black,
            Content = new StackPanel { Margin = new Thickness(15), Children = { timer, fps } } };
        window.Show();
        try
        {
            Capture(window, "roll-before");
            timer.Text = "13h 00m 00s";
            slider.Value = 130;
            fps.Text = "130";
            Capture(window, "roll-start");
            await Task.Delay(50);
            Capture(window, "roll-mid");
            foreach (int value in new[] { 135, 144, 165, 240, 1000, 98, 60 })
            {
                slider.Value = value;
                fps.Text = value.ToString();
                Capture(window, "roll-drag");
                Assert.Equal(value.ToString(), fps.Text);
            }
            await Task.Delay(330);
            Capture(window, "roll-end");
            Assert.Equal("13h 00m 00s", timer.Text);
            model.ReducedMotion = true;
            fps.Text = "Auto";
            Capture(window, "roll-static");
            Assert.Equal("Auto", fps.Text);
        }
        finally { window.Close(); }
    }

    private static void CheckInset(Border frame, Control child, CornerRadius radius, bool top, bool bottom)
    {
        var origin = child.TranslatePoint(default, frame)!.Value;
        var inset = frame.CornerRadius.TopLeft - radius.TopLeft;
        Assert.True(inset > 0);
        Assert.Equal(inset, origin.X, 3);
        Assert.Equal(inset, frame.Bounds.Width - child.Bounds.Width - origin.X, 3);
        if (top) Assert.Equal(inset, origin.Y, 3);
        if (bottom) Assert.Equal(inset, frame.Bounds.Height - child.Bounds.Height - origin.Y, 3);
    }

    [AvaloniaTheory]
    [InlineData(720, 1.25)]
    [InlineData(1180, 1.5)]
    public void ProfileHeaderAndFinalGroupShareTheOuterCornerCentres(int width, double scale)
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = 1, Page = Section.Profiles };
        var window = new MainWindow(model) { Width = width };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var card = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FlagsCard");
            var toggle = card.GetVisualDescendants().OfType<Button>().First();
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            scroll.ScrollToEnd();
            window.UpdateLayout();
            window.MouseMove(toggle.TranslatePoint(new Point(15, 15), window)!.Value);
            Dispatcher.UIThread.RunJobs();
            CheckInset(card, toggle, toggle.CornerRadius, true, true);
            SaveScaled("header");
            foreach (var profile in window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("profile") && b.IsEffectivelyVisible))
            {
                var title = profile.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("profileName"));
                Assert.DoesNotContain(title.TextLayout.TextLines, line => line.HasCollapsed);
                var tile = profile.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("tile"));
                var gap = profile.CornerRadius.TopLeft - tile.CornerRadius.TopLeft;
                var position = tile.TranslatePoint(default, profile)!.Value;
                Assert.Equal(gap, position.X, 3);
                Assert.Equal(gap, position.Y, 3);
                Assert.Equal(gap, profile.Bounds.Height - position.Y - tile.Bounds.Height, 3);
            }
            var point = toggle.TranslatePoint(new Point(15, 15), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            CheckInset(card, toggle, toggle.CornerRadius, true, true);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            scroll.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var groups = card.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("optionCard")).ToArray();
            Assert.NotEmpty(groups);
            CheckInset(card, toggle, toggle.CornerRadius, true, false);
            foreach (var group in groups)
                CheckInset(card, group, group.CornerRadius, false, group == groups.Last());
            SaveScaled("geometry");

            void SaveScaled(string name)
            {
                if (Environment.GetEnvironmentVariable("LUMIO_CAPTURE_DIR") is not { } dir) return;
                var root = (Control)window.Content!;
                using var frame = new RenderTargetBitmap(PixelSize.FromSize(root.Bounds.Size, scale), new Vector(96 * scale, 96 * scale));
                frame.Render(root);
                frame.Save(Path.Combine(dir, $"{name}-{width}.png"));
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CustomTitleBarKeepsOnlyTheResizeFrame()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            foreach (var backdrop in new[] { 0, 1, 2, 3 })
            {
                model.Backdrop = backdrop;
                Assert.Equal(SystemDecorations.BorderOnly, window.SystemDecorations);
                Assert.Equal(OperatingSystem.IsWindows(), window.ExtendClientAreaToDecorationsHint);
                if (OperatingSystem.IsWindows())
                    Assert.Equal(Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome, window.ExtendClientAreaChromeHints);
                Assert.DoesNotContain(window.GetVisualDescendants().OfType<Avalonia.Controls.Chrome.TitleBar>(),
                    bar => bar.IsEffectivelyVisible);
                Assert.True(window.CanResize);
                Assert.Equal(3, window.GetVisualDescendants().OfType<Button>()
                    .Count(b => b.IsEffectivelyVisible && b.Classes.Contains("caption")));
            }
            ClickControl(window, "Maximize or restore");
            Assert.Equal(WindowState.Maximized, window.WindowState);
            ClickControl(window, "Maximize or restore");
            Assert.Equal(WindowState.Normal, window.WindowState);
            ClickControl(window, "Minimize");
            Assert.Equal(WindowState.Minimized, window.WindowState);
            window.WindowState = WindowState.Normal;
            ClickControl(window, "Close");
            Assert.False(window.IsVisible);
        }
        finally { if (window.IsVisible) window.Close(); }
    }

    [AvaloniaFact]
    public async Task StatisticsUpdatesBetweenPlayerChecks()
    {
        // The fake service has no polling loop. Only the visible window timer can update the label.
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, TrackTime = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            ClickControl(window, "Statistics");
            var tick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(model.SessionTime) && model.SessionTime != "0h 00m 00s")
                    tick.TrySetResult();
            };
            model.UpdateClock(true);
            await tick.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Text == model.SessionTime);
            Assert.Equal(0, Store.Load().Tools.Seconds);
            model.UpdateClock(false);
            Assert.Null(model.NextSessionTick);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void StatisticsUsesMainRailAndActivityUsesAdvancedRail()
    {
        var prefs = Store.Load();
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = Enumerable.Range(0, 360).Where(i => i % 3 != 1)
            .ToDictionary(i => today.AddDays(-i), i => 480L + (i * 2657 + 3400) % 9600);
        Store.Save(prefs with { Tools = prefs.Tools with { DailySeconds = days, Seconds = days.Values.Sum(), TrackTime = true } });
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            ClickControl(window, "Statistics");
            Assert.False(model.IsAdvanced);
            Assert.Equal(7, model.WeekDays.Length);
            var status = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("status"));
            window.MouseMove(status.TranslatePoint(new Point(10, 10), window)!.Value);
            Dispatcher.UIThread.RunJobs();
            var pill = status.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "HoverLayer");
            Assert.Equal(1, pill.Opacity);
            Assert.True(pill.CornerRadius.TopLeft >= pill.Bounds.Height / 2);
            Capture(window, "statistics");
            var calendar = window.GetVisualDescendants().OfType<PlayCalendar>().Single();
            ClickAt(window, calendar);
            Assert.True(model.CanAdvanceWeek);
            Assert.NotNull(ToolTip.GetTip(calendar));
            Click(window, "This week");
            Assert.False(model.CanAdvanceWeek);
            ClickControl(window, "Previous week");
            Assert.True(model.CanAdvanceWeek);
            window.Width = 720;
            model.ThemeIndex = 1;
            Capture(window, "compact-statistics");
            ClickControl(window, "Next week");
            Assert.False(model.CanAdvanceWeek);
            window.Width = 1180;
            ClickControl(window, "Advanced");
            ClickControl(window, "Activity");
            Assert.True(model.Activity && model.IsAdvanced);
            ClickControl(window, "Back to main menu");
            Assert.Equal(Section.Statistics, model.Page);
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            scroll.ScrollToEnd();
            window.UpdateLayout();
            var reset = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ResetPlaytime");
            ClickAt(window, reset);
            var dialog = Assert.IsType<Flyout>(reset.Flyout);
            Assert.True(dialog.IsOpen);
            Assert.NotEmpty(Store.Load().Tools.DailySeconds);
            var content = Assert.IsAssignableFrom<Control>(dialog.Content);
            var popup = TopLevel.GetTopLevel(content)!;
            popup.UpdateLayout();
            ClickAt(popup, content.GetVisualDescendants().OfType<Button>().Single());
            Assert.False(dialog.IsOpen);
            Assert.Empty(Store.Load().Tools.DailySeconds);
        }
        finally { window.Close(); }
    }

    private sealed class PreviewResponses(byte[] image) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadAsStringAsync(token);
                using var json = System.Text.Json.JsonDocument.Parse(body);
                var data = json.RootElement.EnumerateArray().Select(item => new
                {
                    requestId = item.GetProperty("requestId").GetString(),
                    state = "Completed",
                    imageUrl = "https://t1.rbxcdn.com/test.png"
                });
                return new HttpResponseMessage { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { data })) };
            }
            return new HttpResponseMessage { Content = new ByteArrayContent(image) };
        }
    }

    [AvaloniaFact]
    public void MenuSelectsQualityAndResetsOnlyThisProfile()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = 1 };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "home-dark");
            Click(window, "Profiles");
            Click(window, "Quality");
            Capture(window, "quality-summary");
            ClickControl(window, "Profile FFlags");
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            window.UpdateLayout();
            scroll.Offset = new Vector(0, 260);
            Capture(window, "quality-open");
            Assert.Equal(1, model.MaxQualityMode);
            ClickControl(window, "Max Quality");
            var combo = window.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => AutomationProperties.GetName(c) == "Max Quality");
            Assert.True(combo.IsDropDownOpen);
            Dispatcher.UIThread.RunJobs();
            var off = Assert.IsType<ComboBoxItem>(combo.ContainerFromIndex(2));
            var popup = TopLevel.GetTopLevel(off)!;
            popup.UpdateLayout();
            var surface = off.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("menuSurface"));
            foreach (int index in new[] { 0, 2 })
            {
                var item = Assert.IsType<ComboBoxItem>(combo.ContainerFromIndex(index));
                var highlight = item.GetVisualChildren().OfType<Border>().Single();
                CheckInset(surface, highlight, highlight.CornerRadius, index == 0, index == 2);
            }
            using (var image = popup.CaptureRenderedFrame())
                if (Environment.GetEnvironmentVariable("LUMIO_CAPTURE_DIR") is { } dir) image?.Save(Path.Combine(dir, "menu.png"));
            ClickAt(popup, off);
            Assert.False(combo.IsDropDownOpen);
            Assert.False(Store.Load().Current.Graphics.MaxQuality);
            model.TextureIndex = 2;
            ClickControl(window, "Reset to defaults");
            Assert.True(Store.Load().Current.Graphics.MaxQuality);
            Assert.Equal(2, model.TextureIndex);
            Assert.False(Store.Load().Profiles[1].Graphics.MaxQuality);
            ClickControl(window, "Max Quality");
            Assert.True(combo.IsDropDownOpen);
            Press(window, PhysicalKey.Escape);
            Assert.False(combo.IsDropDownOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task GallerySlidesBothWaysAndSceneClearsAfterExit()
    {
        var model = new MainViewModel(Store, PlayerService, new GalleryGames()) { ReducedMotion = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            window.UpdateLayout();
            var before = ((ISolidColorBrush)window.Resources["Accent"]!).Color;
            model.Colours.Single(c => c.Value == Highlight.Teal).Choose!.Execute(null);
            Assert.Equal(before, ((ISolidColorBrush)window.Resources["Accent"]!).Color);
            await Task.Delay(300);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(before, ((ISolidColorBrush)window.Resources["Accent"]!).Color);
            model.Browse.Catalog.First().Open.Execute(null);
            var game = model.Experience!;
            await game.Pending;
            window.UpdateLayout();
            var scene = window.FindControl<Image>("SceneImage")!;
            Assert.NotNull(scene.Source);
            var gallery = window.GetVisualDescendants().OfType<Gallery>().Single();
            var incoming = Assert.IsType<Image>(gallery.Children[1]);
            game.NextImageCommand.Execute(null);
            Assert.True(Assert.IsType<TranslateTransform>(incoming.RenderTransform).X > 0);
            game.PreviousImageCommand.Execute(null);
            Assert.True(Assert.IsType<TranslateTransform>(incoming.RenderTransform).X < 0);
            await Task.Delay(650);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Capture(window, "gallery");
            Assert.Null(incoming.RenderTransform);
            Assert.Equal(1, window.FindControl<Grid>("GameScene")!.Opacity);
            model.CloseExperience();
            await Task.Delay(420);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(scene.Source);
        }
        finally { window.Close(); }
    }

    private sealed class GalleryGames : IDiscovery
    {
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) =>
            Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, g.Name, 100, null)
            {
                Gallery = [new Uri("https://tr.rbxcdn.com/first"), new Uri("https://tr.rbxcdn.com/second")]
            }).ToArray());
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage([], null));
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token)
        {
            using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Lumio/Assets/Lumio.png"));
            using var bytes = new MemoryStream();
            asset.CopyTo(bytes);
            return Task.FromResult(bytes.ToArray());
        }
    }

    [AvaloniaFact]
    public void ProfileDropdownEditsActiveFlagsAndGameShortcutPersists()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, GameShortcut = 1 };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Profiles");
            Click(window, "Performance");
            window.UpdateLayout();
            ClickControl(window, "Profile FFlags");
            var panel = window.GetVisualDescendants().OfType<ProfilePage>().Single();
            window.UpdateLayout();
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            scroll.Offset = new Vector(0, 470);
            Capture(window, "profile-flags");
            Assert.Equal(18, model.ProfileGroups.Sum(group => group.Rows.Length));
            Assert.Contains(panel.GetVisualDescendants().OfType<Scrubber>(), c => c.IsEffectivelyVisible);
            OptionRow Quality() => model.ProfileGroups.SelectMany(group => group.Rows)
                .Single(row => row.Spec.Name == "DFIntDebugFRMQualityLevelOverride");
            Assert.Equal("Higher FPS", model.Choices[1].Caption);
            Assert.Equal("Sharper visuals", model.Choices[2].Caption);
            Assert.Equal(1, Quality().Position);
            Quality().Position = 5;
            Assert.Equal("Customized", model.Choices[1].Caption);
            model.Choices[2].Select.Execute(null);
            Assert.Equal(21, Quality().Position);
            model.Choices[1].Select.Execute(null);
            Assert.Equal(5, Quality().Position);
            model.Page = Section.FastFlags;
            Assert.Empty(model.ProfileGroups);
            Assert.Equal(5, model.AdvancedGroups.SelectMany(group => group.Rows)
                .Single(row => row.Spec.Name == "DFIntDebugFRMQualityLevelOverride").Position);
            Assert.Equal(1, Store.Load().GameShortcut);
            Press(window, PhysicalKey.G, RawInputModifiers.Control);
            Assert.False(model.Search.IsOpen);
            Press(window, PhysicalKey.G, RawInputModifiers.Control | RawInputModifiers.Shift);
            Assert.True(model.Search.GamesOnly);
            Press(window, PhysicalKey.G, RawInputModifiers.Control | RawInputModifiers.Shift);
            Assert.True(model.Search.GamesOnly);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task LiveRefreshKeepsCardIdentityOrderAndScrollModel()
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames());
        using var browse = model.Browse;
        browse.SetRecent([Game.Catalog[0].PlaceId]);
        await browse.RecentLoad;
        await browse.MoreCommand.ExecuteAsync(null);
        var before = browse.VisibleGames.ToArray();
        var recent = browse.Recent.Single();
        Assert.True(await browse.RefreshVisibleAsync(before.Take(2)));
        Assert.Equal(before, browse.VisibleGames);
        Assert.Same(recent, browse.Recent.Single());
        Assert.Equal(3, recent.Details?.Playing);
        Assert.Equal(3, before[1].Details?.Playing);
        Assert.Equal(2, before[2].Details?.Playing);
    }

    [AvaloniaFact]
    public async Task HomePreloadsAnotherBatchWithoutScrolling()
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames()) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            window.UpdateLayout();
            await Task.Delay(150);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, window.FindControl<ScrollViewer>("Scroll")!.Offset.Y);
            Assert.True(model.Browse.VisibleGames.Count > 12);
        }
        finally { window.Close(); }
    }

    private sealed class LiveGames : IDiscovery
    {
        private int _round;
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token)
        {
            _round++;
            return Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, g.Name, _round, null)).ToArray());
        }
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage(Game.Catalog, null));
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class FeatureService : IDiscovery
    {
        public Dictionary<Uri, byte[]> Images { get; } = [];
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) => Task.FromResult<GameDetails[]>([]);
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage([], null));
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => Task.FromResult(Images[uri]);
    }

    [AvaloniaFact]
    public async Task SlideshowResumesFromTheSamePointAfterMinimizing()
    {
        var model = new MainViewModel(Store, PlayerService, new FeatureService()) { ReducedMotion = false };
        for (int id = 1; id <= 2; id++)
        {
            var card = new GameCard(new Game(id, id, $"Game {id}", "Adventure"), _ => { });
            var url = new Uri($"https://t0.rbxcdn.com/{id}");
            card.Apply(new GameDetails(id, card.Game.Name, 100, url) { UniverseId = id });
            card.ReplaceThumbnail(new RenderTargetBitmap(new PixelSize(96, 54)), url);
            model.Browse.VisibleGames.Add(card);
        }
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.HomeView;
            async Task WaitForProgress(double previous)
            {
                for (int i = 0; i < 80 && home.Progress <= previous; i++) await Task.Delay(25);
                Assert.True(home.Progress > previous);
            }
            await WaitForProgress(0);
            var slide = home.Rotation.Current;
            var progress = home.Progress;
            window.WindowState = WindowState.Minimized;
            await Task.Delay(300);
            Assert.Equal(progress, home.Progress);
            window.WindowState = WindowState.Normal;
            Assert.Equal(progress, home.Progress);
            await WaitForProgress(progress);
            Assert.Same(slide, home.Rotation.Current);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task FeaturedGameFollowsTheArtAndTheViewport()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-ready");
        PlayerService.Recents = [91, 92];
        var service = new FeatureService();
        var model = new MainViewModel(Store, PlayerService, service) { Minimize = false, ReducedMotion = true, ThemeIndex = 1 };
        await model.PollAsync(true, default);
        // Deterministic covers, including the same universe in both lists.
        void Paint(GameCard card, long id, string name, string colour)
        {
            card.Apply(new GameDetails(card.Game.PlaceId, name, 4250, new Uri($"https://t0.rbxcdn.com/{id}"))
                { UniverseId = id, Genre = "Adventure" });
            var cover = new RenderTargetBitmap(new PixelSize(768, 432));
            using (var dc = cover.CreateDrawingContext())
            {
                dc.FillRectangle(new LinearGradientBrush
                {
                    StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight,
                    GradientStops = { new(Colors.MidnightBlue, 0), new(Color.Parse(colour), 1) }
                }, new Rect(0, 0, 768, 432));
                dc.DrawEllipse(Brushes.LemonChiffon, null, new Point(540, 187), 82, 82);
                dc.DrawGeometry(Brushes.MidnightBlue, null, Geometry.Parse("M0 230L300 100L515 321L670 196L768 258V432H0Z"));
            }
            using var bytes = new MemoryStream();
            cover.Save(bytes);
            service.Images[card.Details!.Thumbnail!] = bytes.ToArray();
            card.ReplaceThumbnail(cover, card.Details.Thumbnail);
        }
        var recent = model.Browse.Recent;
        Paint(recent[0], 100, "Sunset Valley", "#FF8061");
        Paint(recent[1], 200, "Night Shift", "#82AEFF");
        foreach (var (i, name) in new[] { "Sunset Valley", "Summit", "Daybreak", "Northbound" }.Index())
        {
            var card = new GameCard(new Game(300 + i, 100 + i, name, "Adventure"), _ => { });
            Paint(card, 100 + i, name, i % 2 == 0 ? "#FF8061" : "#41DEBB");
            model.Browse.VisibleGames.Add(card);
        }
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.FindControl<HomePage>("HomeView")!;
            var art = window.FindControl<Image>("StageArt")!;
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            var front = home.FindControl<Grid>("Front")!;
            var play = home.FindControl<Button>("PlayFeatured")!;
            Capture(window, "feature");
            Assert.Same(recent[0].Cover, art.Source);
            Assert.Equal(scroll.Bounds.Height, front.Bounds.Height);
            Assert.Same(window.Resources["PlayFill"], play.Background);
            Assert.Same(window.Resources["OnPlay"], play.Foreground);
            ClickControl(window, "Toggle sidebar");
            Capture(window, "feature-expanded");
            Assert.True(home.Previous.Bounds.Left > 120);
            Assert.Equal(0, home.Rotation.Index);
            Assert.Equal(5, home.Rotation.Count);
            Assert.Equal(205, window.FindControl<Border>("PageMarker")!.Width);
            ClickControl(window, "Toggle sidebar");
            window.MouseWheel(new Point(760, 420), new Vector(-1, 0));
            Assert.Same(model.Browse.VisibleGames[1].Cover, art.Source);
            window.MouseWheel(new Point(760, 420), new Vector(0, 1), RawInputModifiers.Shift);
            Assert.Same(recent[0].Cover, art.Source);
            Assert.Equal(0, scroll.Offset.Y);
            ClickControl(window, "Next featured game");
            Assert.Same(model.Browse.VisibleGames[1].Cover, art.Source);
            Assert.Equal(1, home.Rotation.Index);
            ClickControl(window, "Play featured game");
            if (model.PlayFeaturedCommand.ExecutionTask is { } launch) await launch;
            Assert.Equal(301L, PlayerService.Joined?.Place);
            Assert.Same(PlayerService.Installation, PlayerService.JoinedPlayer);
            ClickControl(window, "Previous featured game");
            ClickControl(window, "View featured game");
            Assert.Equal(91L, model.Experience?.Place);
            Press(window, PhysicalKey.Escape);
            Capture(window, "feature-back");
            Assert.Same(recent[0].Cover, art.Source);
            ClickControl(window, "Browse games");
            Assert.True(scroll.Offset.Y > 0);
            window.MouseMove(new Point(4, 5));
            Capture(window, "feature-theme");
            Border[] vignette = [window.HorizontalVignette, window.VerticalVignette];
            Assert.True(RenderOptions.GetRequiresFullOpacityHandling(window.HomeStage));
            Assert.All(vignette, edge => Assert.Equal(1, edge.Opacity));
            Assert.Equal(0, window.ArtLayers.Opacity);
            for (int i = 0; i < 30 && !recent[1].HasThumbnail; i++) await Task.Delay(20);
            Assert.True(recent[1].HasThumbnail);
            var tile = home.FindControl<ItemsControl>("RecentCards")!.ContainerFromIndex(1)!;
            window.MouseMove(tile.TranslatePoint(new Rect(tile.Bounds.Size).Center, window)!.Value);
            Capture(window, "feature-grid");
            Assert.Equal(1, window.ArtLayers.Opacity);
            Assert.Same(recent[1].Cover, art.Source);
            Assert.True(Assert.IsType<BlurEffect>(art.Effect).Radius > 1);
            window.Width = 720;
            window.Height = 590;
            window.MouseMove(new Point(4, 5));
            scroll.Offset = default;
            Capture(window, "feature-small");
            Assert.All(vignette, edge => Assert.Equal(.78, edge.Opacity));
            Assert.Equal(1, window.ArtLayers.Opacity);
            var marker = window.FindControl<Border>("PageMarker")!;
            var selected = window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.IsEffectivelyVisible && b.Classes.Contains("nav") && b.Classes.Contains("current"));
            Assert.Equal(selected.TranslatePoint(default, window), marker.TranslatePoint(default, window));
            Assert.Same(recent[0].Cover, art.Source);
            Assert.Null(art.Effect);
            model.ReducedMotion = false;
            bool entered = false;
            tile.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.OpacityProperty && tile.Opacity < 1) entered = true;
            };
            scroll.Offset = new Vector(0, scroll.Viewport.Height / 2);
            Capture(window, "feature-half");
            Assert.True(entered);
            Assert.All(vignette, edge => Assert.Equal(.89, edge.Opacity, 2));
            Assert.Equal(.5, window.ArtLayers.Opacity, 2);
            Assert.InRange(Assert.IsType<BlurEffect>(art.Effect).Radius, 9, 13);
            // The library is interactive before the hero has scrolled completely away.
            window.MouseMove(tile.TranslatePoint(new Rect(tile.Bounds.Size).Center, window)!.Value);
            Capture(window, "partial-preview");
            Assert.Same(recent[1].Cover, art.Source);
            Assert.Null(window.LeavingArt.Source);
            async Task SettleBackdrop(double target)
            {
                for (int i = 0; i < 50 && window.ArtLayers.Opacity != target; i++)
                {
                    await Task.Delay(20);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                }
            }
            await SettleBackdrop(1);
            Assert.Equal(1, window.ArtLayers.Opacity);
            var previewBlur = Assert.IsType<BlurEffect>(art.Effect).Radius;
            // A headless capture can drain the entire animation. Inspect the layers
            // during the fade itself, including the first frame after pointer exit.
            var frames = new List<(double Opacity, IImage? Cover, double? Blur, IImage? Leaving)>();
            void ObserveFade(object? sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == Visual.OpacityProperty && window.ArtLayers.Opacity is > 0 and < 1)
                    frames.Add((window.ArtLayers.Opacity, art.Source, (art.Effect as BlurEffect)?.Radius, window.LeavingArt.Source));
            }
            window.ArtLayers.PropertyChanged += ObserveFade;
            window.MouseMove(new Point(4, 5));
            Capture(window, "partial-exit");
            await SettleBackdrop(0);
            window.ArtLayers.PropertyChanged -= ObserveFade;
            Assert.True(RenderOptions.GetRequiresFullOpacityHandling(window.ArtLayers));
            Assert.NotEmpty(frames);
            Assert.All(frames, frame =>
            {
                Assert.Same(recent[1].Cover, frame.Cover);
                Assert.Equal(previewBlur, frame.Blur);
                Assert.Null(frame.Leaving);
            });
            Assert.True(frames.Select(f => f.Opacity).SequenceEqual(frames.Select(f => f.Opacity).OrderDescending()));
            Assert.Equal(0, window.ArtLayers.Opacity);
            Assert.Null(art.Source);
            Assert.Null(art.Effect);
            scroll.Offset = default;
            window.UpdateLayout();
            // No animation ticks or delays should be needed on the return to the top.
            Assert.All(vignette, edge => Assert.Equal(.78, edge.Opacity));
            Assert.Equal(1, window.ArtLayers.Opacity);
            Assert.Equal(1, art.Opacity);
            ClickControl(window, "Pause slideshow");
            Assert.Equal("Resume slideshow", AutomationProperties.GetName(home.FindControl<Button>("Pause")!));
            // Trigger directly so we can observe the first frame before the headless dispatcher drains it.
            var next = home.GetVisualDescendants().OfType<Button>()
                .Single(b => AutomationProperties.GetName(b) == "Next featured game");
            var motion = Assert.IsType<TranslateTransform>(art.RenderTransform);
            next.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(motion.X > 0);
            Assert.Equal(0, motion.Y);
            Capture(window, "feature-motion");
            for (var i = 0; i < 50 && motion.X > 0; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.Equal(0, motion.X);
            Assert.Null(art.Effect);
            Assert.Null(window.FindControl<Image>("LeavingArt")!.Source);
            Assert.Same(model.Browse.VisibleGames[1].Cover, art.Source);
            Assert.Equal("Summit", home.FindControl<TextBlock>("GameTitle")!.Text);
            home.SlideControls.Classes.Remove("hint");
            var arrow = home.Next;
            var centre = arrow.TranslatePoint(new Rect(arrow.Bounds.Size).Center, window)!.Value;
            window.MouseMove(centre - new Vector(64, 0));
            Assert.Contains("near", arrow.Classes);
            Assert.DoesNotContain("near", home.Previous.Classes);
            window.MouseMove(centre);
            window.MouseDown(centre, MouseButton.Left);
            await Task.Delay(230);
            Capture(window, "arrow-held");
            Assert.True(arrow.IsPressed);
            Assert.InRange(arrow.RenderTransform!.Value.M11, .89, .97);
            window.MouseUp(centre, MouseButton.Left);
            window.MouseMove(new Point(4, 5));
            await Task.Delay(400);
            Capture(window, "arrow-hidden");
            Assert.False(arrow.IsPressed);
            Assert.DoesNotContain("near", arrow.Classes);
            Assert.Equal(1, arrow.RenderTransform?.Value.M11 ?? 1, 2);
            Assert.Equal(0, arrow.Opacity, 2);
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            Capture(window, "feature-search");
            var input = home.FindControl<TextBox>("GameInput")!;
            Assert.True(input.IsFocused);
            Assert.InRange(input.TranslatePoint(default, scroll)!.Value.Y, 0, scroll.Bounds.Height - input.Bounds.Height);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RecentGridUsesTheSameColumnsAsDiscovery()
    {
        var model = new MainViewModel(Store, PlayerService);
        model.Browse.SetRecent(Game.Catalog.Take(8).Select(g => g.PlaceId).ToArray());
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var cards = window.FindControl<HomePage>("HomeView")!.FindControl<ItemsControl>("RecentCards")!;
            foreach (var (width, columns) in new[] { (1180, 4), (720, 3) })
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var first = cards.ContainerFromIndex(0)!.Bounds;
                var next = cards.ContainerFromIndex(columns)!.Bounds;
                Assert.Equal(first.X, next.X);
                Assert.True(next.Y >= first.Bottom);
                Assert.Equal(first.Y, cards.ContainerFromIndex(columns - 1)!.Bounds.Y);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RecentOverflowSearchesAllLocalGamesAndRestoresHome()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.Browse.SetRecent(Enumerable.Range(101, 12).Select(x => (long)x).ToArray());
        foreach (var card in model.Browse.Recent)
        {
            using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Lumio/Assets/Lumio.png"));
            card.ReplaceThumbnail(new Bitmap(asset));
        }
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.FindControl<HomePage>("HomeView")!;
            Capture(window, "stack");
            Assert.Equal(8, home.RecentCards.ItemCount);
            Assert.Equal(5, Assert.IsType<RecentStack>(home.RecentCards.Items[7]).Games.Length);
            var stack = home.RecentCards.ContainerFromIndex(7)!;
            window.MouseMove(stack.TranslatePoint(new Rect(stack.Bounds.Size).Center, window)!.Value);
            Capture(window, "stack-peek");
            Assert.Contains("peeking", home.Classes);
            ClickControl(window, "View all recently played games");
            Assert.DoesNotContain("peeking", home.Classes);
            Capture(window, "all-history");
            Assert.True(home.InHistory);
            Assert.Equal(12, home.HistoryCards.ItemCount);
            ClickControl(window, "Search history");
            Assert.True(home.HistoryInput.IsFocused);
            home.HistoryInput.Text = "place 112";
            Capture(window, "filtered-history");
            Assert.Equal(1, home.HistoryCards.ItemCount);
            Assert.Same(model.Browse.Recent.Last(), home.HistoryCards.Items[0]);
            model.Browse.Recent.Last().Open.Execute(null);
            Assert.True(model.ViewingGame);
            Press(window, PhysicalKey.Escape);
            Capture(window, "history-return");
            Assert.True(home.InHistory);
            Assert.Equal("place 112", home.HistoryInput.Text);
            Press(window, PhysicalKey.Escape);
            Capture(window, "cleared-history");
            Assert.Equal(12, home.HistoryCards.ItemCount);
            ClickControl(window, "Back to Home");
            Assert.False(home.InHistory);
            window.Width = 720;
            Capture(window, "narrow-stack");
            Assert.Equal(6, home.RecentCards.ItemCount);
            model.Browse.SetRecent([101, 102, 103, 104, 105, 106]);
            Capture(window, "exact-fit");
            Assert.All(home.RecentCards.Items, item => Assert.IsType<GameCard>(item));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HomeKeepsVisibleCoversAndRestoresScrollAcrossNavigation()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var cards = Enumerable.Range(1, 40).Select(i => new GameCard(new Game(i, i, $"Test {i}", "Adventure"), _ => { })).ToArray();
        foreach (var card in cards) model.Browse.VisibleGames.Add(card);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            window.UpdateLayout();
            scroll.Offset = new Vector(0, 510);
            window.UpdateLayout();
            await Task.Delay(160);
            var tiles = window.FindControl<HomePage>("HomeView")!.FindControl<ItemsControl>("DiscoverCards")!;
            var visible = Enumerable.Range(0, tiles.ItemCount).Select(i => tiles.ContainerFromIndex(i)!)
                .Where(tile => tile.TranslatePoint(default, scroll)!.Value.Y is > 10 and < 440)
                .Select(tile => (GameCard)tile.DataContext!).ToArray();
            Assert.True(visible.Length >= 2);
            foreach (var card in visible)
            {
                using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Lumio/Assets/Lumio.png"));
                card.ReplaceThumbnail(new Bitmap(asset));
            }
            var cover = visible[1].Cover;
            model.Browse.Catalog.Last().Open.Execute(null);
            Assert.True(model.ViewingGame);
            await Task.Delay(170);
            Assert.Same(cover, visible[1].Cover);
            model.NavigateCommand.Execute(Section.Profiles);
            await Task.Delay(170);
            Assert.Same(cover, visible[1].Cover);
            model.Page = Section.Home;
            await Task.Delay(170);
            Assert.Equal(510, scroll.Offset.Y);
            Assert.Same(cover, visible[1].Cover);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SearchFilterMenuBlursOnlyFlaggedResults()
    {
        Store.Save(new Preferences { Tools = new Toolkit { Shortcuts = [new(10, "Grow a Garden"), new(11, "Garden Tales")] } });
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            model.Browse.Search.Query = "garden";
            window.UpdateLayout();
            var picker = window.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => AutomationProperties.GetName(c) == "Game search filter");
            Assert.True(picker.IsEffectivelyVisible);
            var labels = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("gameTitle"));
            Assert.IsType<BlurEffect>(labels.Single(t => t.Text == "Grow a Garden").Effect);
            Assert.Null(labels.Single(t => t.Text == "Garden Tales").Effect);
            Capture(window, "search-filter");
            picker.SelectedIndex = 1;
            Assert.Equal("Garden Tales", Assert.Single(model.Browse.Displayed).Name);
            picker.SelectedIndex = 2;
            window.UpdateLayout();
            Assert.Equal(2, model.Browse.Displayed.Count());
            Assert.Null(labels.Single(t => t.Text == "Grow a Garden").Effect);
        }
        finally { window.Close(); }
    }

    private sealed class ServersService : IDiscovery
    {
        public List<(string? Cursor, int Limit)> Pages { get; } = [];
        public Task<ServerPage> ServersAsync(long place, string? cursor, CancellationToken token,
            ServerOrder order, bool excludeFull, int limit)
        {
            Pages.Add((cursor, limit));
            return Task.FromResult(new ServerPage(Enumerable.Range(1, limit)
                .Select(i => new Server(Guid.NewGuid(), i, 50, i + 10, 60)).ToArray(), cursor == null ? "page2" : null));
        }
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage([], null));
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) => Task.FromResult<GameDetails[]>([]);
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => throw new NotSupportedException();
    }

    [AvaloniaFact]
    public async Task CompactCardsOnlyScrollAndPrefetchAfterShowAll()
    {
        var service = new ServersService();
        var model = new MainViewModel(Store, PlayerService, service) { ReducedMotion = true };
        var window = new MainWindow(model) { Width = 770 };
        window.Show();
        try
        {
            model.Browse.Catalog.First().Open.Execute(null);
            var game = model.Experience!;
            await game.ToggleServersCommand.ExecuteAsync(null);
            window.UpdateLayout();
            var browser = window.FindControl<ExperiencePage>("ExperienceView")!.GetVisualDescendants().OfType<ServerBrowser>().Single();
            var list = browser.FindControl<ScrollViewer>("List")!;
            Assert.Equal(2 * game.Browser.Columns, game.Browser.Visible.Count);
            var server = list.GetVisualDescendants().OfType<ServerTile>().First();
            var frame = Assert.IsType<Border>(server.Content);
            var join = frame.GetVisualDescendants().OfType<Button>().Single();
            CheckInset(frame, join, join.CornerRadius, false, true);
            Assert.Equal(0, list.ScrollBarMaximum.Y);
            Assert.Single(service.Pages);
            await game.Browser.ToggleCommand.ExecuteAsync(null);
            window.UpdateLayout();
            Assert.True(list.ScrollBarMaximum.Y > 0);
            Assert.Equal(50, service.Pages.Last().Limit);
            window.FindControl<ScrollViewer>("Scroll")!.Offset = new Vector(0, 280);
            Capture(window, "server-all");
            model.ReducedMotion = false;
            Assert.Contains("motion", window.Classes);
            Assert.Equal(0, list.Offset.Y);
            var point = list.TranslatePoint(new Point(120, 64), window)!.Value;
            var offsets = new List<double>();
            list.PropertyChanged += (_, e) =>
            {
                if (e.Property == ScrollViewer.OffsetProperty) offsets.Add(list.Offset.Y);
            };
            window.MouseWheel(point, new Vector(0, -1), RawInputModifiers.None);
            Assert.Contains(offsets, y => y > 0 && y < 96);
            await Task.Delay(260);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(list.Offset.Y, 95, 97);
            model.ReducedMotion = true;
            list.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("page2", service.Pages.Last().Cursor);
            Assert.Equal(100, game.Browser.Visible.Count);
            await game.Browser.ToggleCommand.ExecuteAsync(null);
            window.UpdateLayout();
            Assert.Equal(0, list.ScrollBarMaximum.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task GameEntranceAndServerExpansionAnimateToRest()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            model.Browse.Catalog.First().Open.Execute(null);
            var page = window.FindControl<ExperiencePage>("ExperienceView")!;
            var play = page.FindControl<Grid>("PlaySlot")!;
            Assert.True(play.Opacity < 1);
            var vm = model.Experience!;
            for (var i = 1; i <= 8; i++)
                vm.Servers.Add(new ServerRow(new Server(Guid.NewGuid(), i, 12, 30, 60), vm.Back));
            window.UpdateLayout();
            var panel = page.GetVisualDescendants().OfType<ServerPanel>().Single();
            vm.ShowServers = true;
            window.UpdateLayout();
            Assert.Equal(0, panel.Bounds.Height);
            await Task.Delay(600);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(panel.Bounds.Height > 300);
            Assert.Equal(1, play.Opacity);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HistoryArrowsPageAndServerPanelMovesStats()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.Browse.SetRecent(Game.Catalog.Take(8).Select(g => g.PlaceId).ToArray());
        using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Lumio/Assets/Lumio.png"));
        using var bytes = new MemoryStream();
        asset.CopyTo(bytes);
        using var http = new HttpClient(new PreviewResponses(bytes.ToArray()));
        var window = new MainWindow(model, http);
        async Task WaitForPreview()
        {
            for (int i = 0; i < 50; i++)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
                if (window.GetVisualDescendants().OfType<PreviewImage>().Any(p => p.IsEffectivelyVisible && p.Source != null)) return;
                await Task.Delay(30);
            }
            Assert.Fail("No visible preview decoded.");
        }
        window.Show();
        try
        {
            Capture(window, "history-row");
            var recent = window.FindControl<HomePage>("HomeView")!.FindControl<ItemsControl>("RecentCards")!;
            Assert.Equal(model.Browse.Recent.Length, recent.ItemCount);
            model.Browse.Recent.First().Open.Execute(null);
            Capture(window, "before-servers");
            var page = window.FindControl<ExperiencePage>("ExperienceView")!;
            var stats = page.FindControl<Border>("Stats")!;
            var start = stats.Bounds.Y;
            var vm = model.Experience!;
            for (var i = 1; i <= 9; i++)
                vm.Servers.Add(new ServerRow(new Server(Guid.NewGuid(), i, 12, 30, 60) { PlayerTokens = ["one", "two", "three", "four", "five"] }, vm.Back));
            ClickControl(window, "Public servers");
            await WaitForPreview();
            Capture(window, "open-servers");
            Assert.True(stats.Bounds.Y > start + 300);
            ClickControl(window, "Public servers");
            Capture(window, "closed-servers");
            Assert.Equal(start, stats.Bounds.Y);
            model.NavigateCommand.Execute(Section.Mods);
            model.Community = [new PackListing(new CommunityPack("Example", "Studio", "Sample pack",
                "https://cdn.froststrap.xyz/Download/Test.zip", new string('A',64),
                "https://cdn.froststrap.xyz/Thumbnails/Test.png"), new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => Task.CompletedTask))];
            window.UpdateLayout();
            window.FindControl<ScrollViewer>("Scroll")!.ScrollToEnd();
            window.UpdateLayout();
            await WaitForPreview();
            Capture(window, "mod-preview");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void TypingGlideRestoresNativeCaretOnBlurAndHonoursReducedMotion()
    {
        var model = new MainViewModel(Store, PlayerService);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var caret = window.FindControl<Border>("TypingCaret")!;
            var moved = false;
            var positions = new List<double>();
            var transform = Assert.IsType<TranslateTransform>(caret.RenderTransform);
            transform.PropertyChanged += (_, e) =>
            {
                if (e.Property == TranslateTransform.XProperty && caret.IsVisible) positions.Add(transform.X);
            };
            caret.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.IsVisibleProperty && caret.IsVisible) moved = true;
            };
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            window.KeyTextInput("a");
            Dispatcher.UIThread.RunJobs();
            window.KeyTextInput("b");
            Dispatcher.UIThread.RunJobs();
            Assert.True(moved);
            foreach (var letter in "cdefghi")
            {
                window.KeyTextInput(letter.ToString());
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.NotEmpty(positions);
            Assert.Equal(positions.Order(), positions);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.False(caret.IsVisible);
            model.ReducedMotion = true;
            moved = false;
            window.KeyTextInput("c");
            Dispatcher.UIThread.RunJobs();
            Assert.False(moved);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void FoldedNavigationNeverSamplesPreviousSelection()
    {
        var model = new MainViewModel(Store, PlayerService) { ThemeIndex = 1, Backdrop = 2, MotionBlur = 100 };
        model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var rail = window.FindControl<Grid>("Navigation")!;
            var glass = rail.GetVisualDescendants().OfType<RailGlass>().ToArray();
            Assert.NotEmpty(glass);
            foreach (var title in new[] { "Profiles", "Graphics", "Profiles", "Home" })
            {
                var button = rail.GetVisualDescendants().OfType<Button>()
                    .Single(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == title);
                var centre = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
                window.MouseMove(centre);
                window.MouseDown(centre, MouseButton.Left);
                Assert.Null(button.Effect);
                window.MouseUp(centre, MouseButton.Left);
                window.MouseMove(new Point(360, 32));
                Capture(window, "rail-" + title);
                Assert.All(glass, g => Assert.False(g.BlurContent));
                Assert.Contains("current", button.Classes);
            }
            ClickControl(window, "Toggle sidebar");
            Assert.All(glass, g => Assert.True(g.BlurContent));
            ClickControl(window, "Profiles");
            Assert.All(glass, g => Assert.False(g.BlurContent));
            Assert.Null(rail.Effect);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SidebarToggleStaysAnchoredAndSearchReopensDuringExit()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        Assert.Equal(Highlight.Blue, model.Highlight);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var toggle = window.FindControl<Button>("Collapse")!;
            Assert.Contains("folded", window.Classes);
            ClickAt(window, toggle);
            Assert.DoesNotContain("folded", window.Classes);
            var origin = toggle.Bounds.Center;
            ClickAt(window, toggle);
            Assert.Contains("folded", window.Classes);
            Assert.Equal(origin, toggle.Bounds.Center);
            window.MouseMove(new Point(340, 40));
            Capture(window, "folded");
            Assert.Equal(1, window.FindControl<Border>("RailLogo")!.Opacity);
            window.MouseMove(new Point(35, 38));
            Capture(window, "hover-toggle");
            Assert.Equal(0, window.FindControl<Border>("RailLogo")!.Opacity);
            ClickAt(window, toggle);
            Assert.DoesNotContain("folded", window.Classes);
            ClickAt(window, toggle);
            model.Browse.Catalog.First().Open.Execute(null);
            Capture(window, "experience");
            Assert.True(model.ViewingGame);
            Press(window, PhysicalKey.Escape);
            Assert.False(model.ViewingGame);
            model.ReducedMotion = false;
            var panel = window.FindControl<SearchPanel>("Spotlight")!;
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(model.Search.IsOpen);
            // RunJobs drains animation frames. Inspect the start of dismissal synchronously.
            model.Search.CloseCommand.Execute(null);
            Assert.True(panel.IsVisible);
            Assert.False(panel.IsHitTestVisible);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(panel.IsHitTestVisible);
            model.ReducedMotion = true;
            Press(window, PhysicalKey.Escape);
            Assert.False(panel.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PageMotionUsesSidebarOrderAndHonoursReduceMotion()
    {
        var model = new MainViewModel(Store, PlayerService);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var pages = window.FindControl<Grid>("Pages")!;
            var offset = Assert.IsType<TranslateTransform>(pages.RenderTransform);
            var marker = window.FindControl<Border>("PageMarker")!;
            var position = Assert.IsType<TranslateTransform>(marker.RenderTransform);
            var home = position.Y;
            Assert.True(home > 0);
            model.NavigateCommand.Execute(Section.Settings);
            Assert.True(offset.Y > 0);
            model.NavigateCommand.Execute(Section.Activity);
            Assert.True(offset.Y < 0);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "About Lumio";
            model.Search.Activate();
            Assert.True(model.About);
            Assert.True(offset.Y > 0);

            model.ReducedMotion = true;
            Assert.Equal(0, offset.Y);
            Assert.Equal(1, pages.Opacity);
            Assert.True(position.Y > home);
            model.NavigateCommand.Execute(Section.Home);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(home, position.Y);
            Assert.Equal(0, offset.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ColourThemesApplyToBothModesPreviewsAndSearch()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Settings");
            ClickControl(window, "Teal");
            Assert.Equal(Enum.GetValues<ColourScheme>().Length, model.Themes.Length);
            foreach (var family in ThemeFamily.All)
            {
                ClickControl(window, $"{family.Name} colour theme");
                Assert.Equal(family.Name, Store.Load().Scheme);
                Assert.Equal(Highlight.Teal, model.Highlight);
                Assert.Same(family, Assert.Single(model.Themes, t => t.Selected).Family);
                Assert.All(window.GetVisualDescendants().OfType<ThemePreview>(), p => Assert.Same(family, p.Family));
                foreach (var mode in new[] { Appearance.Dark, Appearance.Light })
                {
                    ClickControl(window, $"{mode} theme");
                    var colours = mode == Appearance.Dark ? family.Dark : family.Light;
                    Assert.Same(colours.Surface, window.FindControl<Border>("Shell")!.Background);
                    Assert.Null(window.FindControl<Border>("Sidebar")!.Background);
                    var accent = ((ISolidColorBrush)window.Resources["SolidAccent"]!).Color;
                    if (family.Name == ColourScheme.Mono)
                    {
                        Assert.Equal(((ISolidColorBrush)colours.Ink).Color, accent);
                        Assert.Equal(accent, ((ISolidColorBrush)window.Resources["PlayFill"]!).Color);
                        Assert.Equal(mode == Appearance.Dark ? Colors.Black : Colors.White,
                            ((ISolidColorBrush)window.Resources["OnPlay"]!).Color);
                    }
                    else Assert.Equal(Color.Parse("#119A99"), accent);
                    if (Environment.GetEnvironmentVariable("LUMIO_CAPTURE_DIR") != null)
                        Capture(window, $"{family.Name}-{mode}");
                }
            }
            ClickControl(window, "Open Lumio on GitHub");
            Assert.Equal(Destination.Repository, PlayerService.Opened);
            Assert.False(model.Dark);
            ClickControl(window, "Dark theme");
            Assert.True(model.Dark);
            Assert.Equal(ColourScheme.Mono, model.CurrentTheme.Name);
            ClickControl(window, "System theme");
            ClickControl(window, "Ocean colour theme");
            Assert.True(model.SystemSelected);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "Iris";
            model.Search.Activate();
            Assert.Equal(ColourScheme.Iris, model.CurrentTheme.Name);
            var restored = new MainViewModel(Store, PlayerService);
            Assert.Equal(ColourScheme.Iris, restored.CurrentTheme.Name);
            Assert.True(restored.SystemSelected);
            Assert.Equal(Highlight.Teal, restored.Highlight);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HomeWheelMovesImmediatelyAndStopsWhenLeavingHome()
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames());
        var window = new MainWindow(model);
        window.Show();
        try
        {
            window.UpdateLayout();
            var viewer = window.GetVisualDescendants().OfType<ScrollViewer>().Single(c => c.Name == "Scroll");
            var point = new Point(700, 420);
            window.MouseWheel(point, new Vector(0, -1));
            var first = viewer.Offset.Y;
            Assert.InRange(first, 1, 96);
            window.MouseWheel(point, new Vector(0, 1));
            Assert.True(viewer.Offset.Y < first);
            window.MouseWheel(point, new Vector(0, -1));
            model.NavigateCommand.Execute(Section.Settings);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, viewer.Offset.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HomeAndSpotlightHaveIndependentGameSearchAndKeyboardNavigation()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "home-new");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("highlight colour");
            Assert.False(model.Search.Empty);
            ClickControl(window, "Search Roblox games");
            Assert.True(model.Search.Empty);
            Press(window, PhysicalKey.Escape);
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            window.KeyTextInput("horror");
            Assert.Equal(2, model.Browse.Displayed.Count());
            Capture(window, "home-search");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("adventure");
            Assert.False(model.Search.GamesOnly);
            ClickControl(window, "Search Roblox games");
            Assert.True(model.Search.GamesOnly);
            Assert.Equal(4, model.Search.Results.Length);
            Assert.All(model.Search.Results, r => Assert.Equal("Game", r.Group));
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal(1, model.Search.Index);
            Capture(window, "games-pill");
            Press(window, PhysicalKey.Enter);
            Assert.Equal(16732694052L, model.Experience?.Place);
            Assert.False(model.Search.IsOpen);
            Assert.Equal("horror", model.Browse.Search.Query);
            Press(window, PhysicalKey.G, RawInputModifiers.Control);
            Assert.True(model.Search.GamesOnly);
            Assert.True(model.Search.IsOpen);
            window.KeyTextInput("pizza");
            Assert.Equal("Work at a Pizza Place", Assert.Single(model.Search.Results).Label);
            Press(window, PhysicalKey.Escape);
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            Press(window, PhysicalKey.Escape);
            Assert.False(model.Browse.Search.Active);
            Assert.Same(model.Browse.VisibleGames, model.Browse.Displayed);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AdvancedPagesScrollSmoothlyWithFadingEdgesAndActiveGlyph()
    {
        var model = new MainViewModel(Store, PlayerService);
        var window = new MainWindow(model) { Height = 600 };
        window.Show();
        try
        {
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            var shell = window.FindControl<Border>("Shell")!;
            Assert.Equal(new CornerRadius(14), shell.CornerRadius);
            model.NavigateCommand.Execute(Section.GlobalSettings);
            Capture(window, "global-top");
            var glyph = Assert.Single(window.GetVisualDescendants().OfType<Glyph>(),
                g => g.Filled && g.IsEffectivelyVisible);
            Assert.Equal("Sliders", glyph.Kind);
            var point = new Point(700, 420);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.NotNull(scroll.OpacityMask);
            window.MouseWheel(point, new Vector(0, -1));
            var first = scroll.Offset.Y;
            Assert.InRange(first, 1, 96);
            window.MouseWheel(point, new Vector(0, 1));
            Assert.True(scroll.Offset.Y < first);
            model.ReducedMotion = true;
            scroll.Offset = new Vector(0, 120);
            Capture(window, "global-edges");
            var mask = Assert.IsType<LinearGradientBrush>(scroll.OpacityMask);
            Assert.Equal(0, mask.GradientStops[0].Color.A);
            Assert.Equal(0, mask.GradientStops.Last().Color.A);
            scroll.ScrollToEnd();
            Capture(window, "global-end");
            mask = Assert.IsType<LinearGradientBrush>(scroll.OpacityMask);
            Assert.Equal(255, mask.GradientStops.Last().Color.A);
            model.NavigateCommand.Execute(Section.About);
            Capture(window, "about");
            Assert.Null(scroll.OpacityMask);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void GameCoverOnlyShowsLiveArt()
    {
        var card = new GameCard(Game.Catalog[0], _ => { });
        Assert.Null(card.Cover);
        Assert.True(card.ShowPlaceholder);
        var live = new RenderTargetBitmap(new PixelSize(10, 10));
        card.ReplaceThumbnail(live);
        Assert.Same(live, card.Cover);
        card.ReplaceThumbnail(null);
        Assert.Null(card.Cover);
        var remote = new GameCard(new Game(123, 321, "Test", "Adventure"), _ => { });
        Assert.True(remote.ShowPlaceholder);
        remote.ReplaceThumbnail(new RenderTargetBitmap(new PixelSize(10, 10)));
        Assert.False(remote.ShowPlaceholder);
        remote.ReplaceThumbnail(null);
        Assert.True(remote.ShowPlaceholder);
    }

    [AvaloniaFact]
    public async Task HomePickerSelectsSavesAndLaunchesTheChosenProfile()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-test");
        var model = new MainViewModel(Store, PlayerService) { Minimize = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var picker = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Picker");
            var flyout = Assert.IsType<Flyout>(picker.Flyout);
            void Choose(string name)
            {
                ClickControl(window, "Choose launch profile");
                Assert.True(flyout.IsOpen);
                var content = Assert.IsAssignableFrom<Control>(flyout.Content);
                var popup = TopLevel.GetTopLevel(content)!;
                popup.UpdateLayout();
                using (var frame = popup.CaptureRenderedFrame())
                    if (Environment.GetEnvironmentVariable("LUMIO_CAPTURE_DIR") is { } directory)
                        frame?.Save(Path.Combine(directory, "picker.png"));
                var label = content.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == name);
                ClickAt(popup, label.FindAncestorOfType<Button>()!);
                Assert.False(flyout.IsOpen);
            }

            Choose("Performance");
            Assert.Equal("Performance", model.ActiveName);
            Assert.Equal("Performance", Store.Load().Current.Name);
            Choose("Quality");
            Assert.Equal("Quality", model.ActiveName);
            Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Quality");
            Click(window, "Launch Roblox");
            if (model.LaunchCommand.ExecutionTask is { } task) await task;
            Assert.Equal(Profile.Create(Preset.Quality).Graphics, PlayerService.Launched);
            Choose("Manage profiles");
            Assert.True(model.Profiles);
            Click(window, "New profile");
            model.NewName = "High detail";
            Click(window, "Create");
            Click(window, "Home");
            Choose("Balanced");
            Choose("High detail");
            Assert.Equal("High detail", Store.Load().Current.Name);
            Assert.True(model.CanDelete);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ThemesPersistAndPreviewsFollowTheSidebar()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Settings");
            var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PreviewTitle");
            var pages = model.PrimaryPages.Concat(model.AdvancedPages).Concat(model.FooterPages).Select(item => item.Page).ToArray();
            Assert.Equal(Enum.GetValues<Section>().Length, pages.Length);
            Assert.Equal(Section.Home, pages.First());
            Assert.Equal(3, window.GetVisualDescendants().OfType<ThemePreview>().Count());
            foreach (var page in pages)
            {
                Assert.Equal($"Preview · {NavigationItem.Label(page)}", title.Text);
                Capture(window, $"preview-{page}");
                ClickControl(window, "Next preview");
                Assert.True(model.Settings);
            }
            Assert.Equal("Preview · Home", title.Text);
            ClickControl(window, "Previous preview");
            Assert.Equal($"Preview · {pages.Last()}", title.Text);
            ClickControl(window, "Back to main menu");
            Click(window, "Settings");
            Assert.Equal("Preview · Home", title.Text);

            foreach (var theme in new[] { Appearance.Dark, Appearance.System, Appearance.Light })
            {
                ClickControl(window, $"{theme} theme");
                Assert.Equal(theme, Store.Load().Theme);
                var chosen = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("theme")
                    && b.Classes.Contains("chosen"));
                Assert.Equal(theme, chosen.CommandParameter);
                Capture(window, $"theme-{theme}");
            }
            window.Width = 720;
            window.Height = 590;
            Capture(window, "themes-compact");
            ClickControl(window, "Dark theme");
            Assert.True(model.Dark);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void NavigateAndCustomize()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "home");
            Click(window, "Profiles");
            Click(window, "Performance");
            Assert.Equal("Performance", model.ActiveName);
            Assert.Equal(1, model.TextureIndex);

            Assert.True(model.Profiles);
            Click(window, "New profile");
            model.NewName = "Custom";
            Click(window, "Create");
            Assert.Equal("Custom", model.ActiveName);
            Capture(window, "profiles");
            Click(window, "Edit graphics");
            Assert.True(model.GraphicsPage);
            Capture(window, "graphics");
            Click(window, "Statistics");
            Click(window, "Advanced");
            ClickControl(window, "Activity");
            Capture(window, "activity");
            ClickControl(window, "Back to main menu");
            Click(window, "Settings");
            Capture(window, "settings");
            var previews = window.GetVisualDescendants().OfType<ThemePreview>().ToArray();
            Assert.Equal(3, previews.Length);
            foreach (var preview in previews)
            {
                var borders = preview.GetVisualAncestors().OfType<Border>().Take(2).ToArray();
                CheckInset(borders[1], borders[0], borders[0].CornerRadius, true, false);
            }
            ClickControl(window, "Back to main menu");
            Assert.Equal(Section.Statistics, model.Page);
            Click(window, "Home");
            model.ThemeIndex = 1;
            Assert.True(model.Dark);
            window.Width = 720;
            Capture(window, "compact");
            Assert.Contains("compact", window.Classes);
            Click(window, "Open Roblox");
            Assert.Equal(Destination.Website, PlayerService.Opened);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RapidNavigationAndPlayerLaunch()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-test");
        var model = new MainViewModel(Store, PlayerService) { Minimize = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Profiles");
            Click(window, "Graphics");
            Click(window, "Home");
            await Task.Delay(300);
            Assert.True(model.Home);
            Capture(window, "player");
            Click(window, "Profiles");
            Click(window, "Quality");
            Click(window, "Home");
            Click(window, "Launch Roblox");
            if (model.LaunchCommand.ExecutionTask is { } task) await task;
            Assert.Equal(Texture.Maximum, PlayerService.Launched?.Texture);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void KeyboardSearchAndHighlight()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "initial");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(model.Search.IsOpen);
            Capture(window, "spotlight");
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal(1, model.Search.Index);
            Press(window, PhysicalKey.ArrowUp);
            Assert.Equal(0, model.Search.Index);
            window.KeyTextInput("highlight");
            Capture(window, "query");
            Assert.Equal("Highlight colour", Assert.Single(model.Search.Results).Label);
            Press(window, PhysicalKey.Enter);
            Assert.True(model.Settings);
            Assert.False(model.Search.IsOpen);
            ClickControl(window, "Rose");
            Assert.Equal(Highlight.Rose, model.Highlight);
            Capture(window, "appearance");
            ClickControl(window, "Back to main menu");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("no result here");
            Assert.True(model.Search.Empty);
            Press(window, PhysicalKey.Escape);
            Assert.False(model.Search.IsOpen);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("pizza");
            Press(window, PhysicalKey.Enter);
            Assert.Equal(192800L, model.Experience?.Place);
        }
        finally { window.Close(); }
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    [AvaloniaFact]
    public async Task MouseSearchAndRecentGames()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-ready");
        PlayerService.Recents = [2753915549, 123456];
        var model = new MainViewModel(Store, PlayerService, new LiveGames()) { ReducedMotion = true };
        await model.PollAsync(true, default);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "recent");
            var home = window.FindControl<HomePage>("HomeView")!;
            Button Tile(string name) => home.FindControl<ItemsControl>(name)!.GetVisualDescendants()
                .OfType<Button>().First(b => b.Classes.Contains("game"));
            foreach (var width in new[] { 1180, 720, 1180 })
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var recent = Tile("RecentCards");
                var discover = Tile("DiscoverCards");
                Assert.True(recent.Bounds.Width > 140);
                Assert.InRange(Math.Abs(recent.Bounds.Width - discover.Bounds.Width), 0, 1);
                Assert.Equal(discover.Bounds.Height, recent.Bounds.Height);
            }
            Click(window, "Place 123456");
            Assert.Equal(123456, model.Experience?.Place);
            ClickControl(window, "Search");
            Assert.True(model.Search.IsOpen);
            var results = window.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible).ToArray();
            ClickAt(window, results.First(i => i.DataContext is SearchResult { Label: "Profiles" }));
            Assert.True(model.Profiles);
            Assert.False(model.Search.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AdvancedOverlayReturnsToPriorPageAndGlobalSettingsPersist()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Quick Play");
            Assert.Equal(Section.QuickPlay, model.Page);
            Capture(window, "quick-play");
            Click(window, "Customize");
            Capture(window, "customize");
            Click(window, "Save cursor set");
            Assert.Single(Store.Load().Tools.Packs);
            Click(window, "Advanced");
            Assert.True(model.IsAdvanced);
            Assert.Equal(Section.Bootstrapper, model.Page);
            foreach (var item in model.AdvancedPages)
            {
                ClickControl(window, item.Title);
                Assert.Equal(item.Page, model.Page);
                Capture(window, $"advanced-{item.Page}");
            }
            ClickControl(window, "Global settings");
            ClickControl(window, "FPS limit");
            Assert.Equal("144", Store.Load().Tools.Globals["FramerateCap"]);
            var input = window.GetVisualDescendants().OfType<Scrubber>()
                .Single(n => n.IsEffectivelyVisible && AutomationProperties.GetName(n) == "FramerateCap");
            input.Value = 240;
            Assert.Equal("240", Store.Load().Tools.Globals["FramerateCap"]);
            ClickControl(window, "Back to main menu");
            Assert.Equal(Section.Customize, model.Page);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "DFFlagDisableDPIScale";
            model.Search.Activate();
            Assert.Equal(Section.FastFlags, model.Page);
            ClickControl(window, "Preserve native resolution");
            Assert.Equal("True", Store.Load().Current.Graphics.Overrides()["DFFlagDisableDPIScale"]);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Equal(Section.Customize, model.Page);
            window.Width = 720;
            window.Height = 590;
            Dispatcher.UIThread.RunJobs();
            Capture(window, "compact-before");
            ClickControl(window, "Advanced");
            Assert.Equal(Section.Bootstrapper, model.Page);
            ClickControl(window, "Roblox website");
            Assert.Equal(Destination.Website, PlayerService.Opened);
            ClickControl(window, "Server status");
            Assert.Equal(Destination.Status, PlayerService.Opened);
            ClickControl(window, "Integrations");
            Assert.Equal(Section.Integrations, model.Page);
            Capture(window, "compact-advanced");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SettingsRailScrollsAndTracksTheSectionWithoutChangingPages()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model) { Width = 720, Height = 610 };
        window.Show();
        try
        {
            model.Page = Section.Profiles;
            model.Page = Section.Settings;
            Capture(window, "settings-small");
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            Assert.DoesNotContain(model.AdvancedPages, p => p.Title == "Appearance");
            Assert.False(model.PlayerSection);
            model.ReducedMotion = false;
            // A busy renderer can finish the animation during ForceRenderTimerTick.
            // Check the path taken, regardless of the exact frame sampled when it returns.
            var offsets = new List<double>();
            scroll.ScrollChanged += (_, _) => offsets.Add(scroll.Offset.Y);
            ClickControl(window, "Go to Roblox Player");
            await Task.Delay(90);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Dispatcher.UIThread.RunJobs();
            var end = scroll.Extent.Height - scroll.Viewport.Height;
            Assert.Contains(offsets, y => y >= 1 && y <= end - 1);
            await Task.Delay(550);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Capture(window, "settings-player");
            Assert.True(model.PlayerSection);
            Assert.True(model.Settings);
            Assert.InRange(scroll.Offset.Y, end - 1, end + 1);
            model.ReducedMotion = true;
            ClickControl(window, "Go to Appearance");
            Assert.Equal(0, scroll.Offset.Y);
            Assert.False(model.PlayerSection);
            scroll.ScrollToEnd();
            Capture(window, "settings-scrolled");
            Assert.True(model.PlayerSection);
            Press(window, PhysicalKey.Escape);
            Assert.True(model.Profiles);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MotionAndAcrylicSlidersPersistAndZeroDisablesBlur()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Settings");
            var page = window.FindControl<PreferencesPage>("PreferencesView")!;
            var blur = page.FindControl<Scrubber>("BlurSlider")!;
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            model.Backdrop = 2;
            page.FindControl<Scrubber>("MotionSlider")!.Value = 22;
            blur.Value = 75;
            var restored = new MainViewModel(Store, PlayerService);
            Assert.True(restored.Acrylic);
            foreach (var resource in new[] { "Rail", "Sidebar", "CardSurface", "OverlaySurface" })
                Assert.InRange(((ISolidColorBrush)window.Resources[resource]!).Opacity, .01, .95);
            Assert.Equal(22, restored.MotionBlur);
            Assert.Equal(75, restored.AcrylicStrength);
            scroll.Offset = new Vector(0, 440);
            Capture(window, "acrylic");
            blur.Value = 0;
            Assert.DoesNotContain(WindowTransparencyLevel.AcrylicBlur, window.TransparencyLevelHint);
            blur.Value = 50;
            Assert.Contains(WindowTransparencyLevel.AcrylicBlur, window.TransparencyLevelHint);
            model.Backdrop = 1;
            Assert.False(blur.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void SlidersMapOnlyToSupportedValues()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.GlobalSettings };
        OptionRow Row(string name) => model.Groups.SelectMany(g => g.Rows).Single(r => r.Spec.Name == name);
        var fps = Row("FramerateCap");
        fps.Enabled = true;
        fps.Position = 0;
        Assert.Equal("-1", Store.Load().Tools.Globals["FramerateCap"]);
        fps.Position = 240;
        Assert.Equal("240", Store.Load().Tools.Globals["FramerateCap"]);
        var sensitivity = Row("MouseSensitivity");
        sensitivity.Enabled = true;
        sensitivity.Position = 0;
        Assert.Equal("0.001", Store.Load().Tools.Globals["MouseSensitivity"]);
        sensitivity.Position = .85;
        Assert.Equal("0.85", Store.Load().Tools.Globals["MouseSensitivity"]);
        model.Page = Section.FastFlags;
        var samples = Row("FIntDebugForceMSAASamples");
        samples.Enabled = true;
        for (var i = 0; i < 5; i++)
        {
            samples.Position = i;
            Assert.Equal(new[] { 0, 1, 2, 4, 8 }[i], samples.Number);
        }
        Assert.False((model.Tools with { AcrylicStrength = 101 }).Valid());
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FeedReturnAnimatesAndHonoursReducedMotion(bool reduced)
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames()) { ReducedMotion = reduced };
        var window = new MainWindow(model) { Height = 610 };
        window.Show();
        try
        {
            await model.Browse.MoreCommand.ExecuteAsync(null);
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            var top = window.FindControl<Button>("ToTop")!;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            scroll.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(top.IsVisible);
            // The 25 px entrance can move the 46 px button past the sampled
            // centre between mouse events. Hit-test only once it has landed.
            // Avalonia supplies an intermediate TransformOperations while the
            // button style transitions to the final translation.
            for (int i = 0; i < 40 && top.RenderTransform is not TranslateTransform { Y: 0 }; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Equal(0, Assert.IsType<TranslateTransform>(top.RenderTransform).Y);
            Assert.Equal(1, top.Opacity);
            var bottom = scroll.Offset.Y;
            // Capture intermediate frames even if rendering drains several frames at once.
            var positions = new List<double>();
            scroll.PropertyChanged += (_, args) =>
            {
                if (args.Property == ScrollViewer.OffsetProperty) positions.Add(scroll.Offset.Y);
            };
            bool clicked = false;
            top.Click += (_, _) => clicked = true;
            ClickAt(window, top);
            Assert.True(clicked);
            if (!reduced)
            {
                for (int i = 0; i < 40 && scroll.Offset.Y > 0; i++)
                {
                    await Task.Delay(25);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    Dispatcher.UIThread.RunJobs();
                }
                Assert.Contains(positions, y => y > 0 && y < bottom);
                Assert.Equal(positions.OrderDescending(), positions);
            }
            else Assert.DoesNotContain(positions, y => y > 0 && y < bottom);
            window.UpdateLayout();
            Assert.Equal(0, scroll.Offset.Y);
            Assert.False(top.IsVisible);
        }
        finally { window.Close(); }
    }

    private static void ClickControl(Window window, string name)
    {
        window.UpdateLayout();
        var control = window.GetVisualDescendants().OfType<Control>()
            .First(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);
        ClickAt(window, control);
    }

    private static void ClickAt(TopLevel window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void Click(Window window, string text)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var label = window.GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(t => t.IsEffectivelyVisible && t.Text == text && t.FindAncestorOfType<Button>() != null);
        if (label == null)
        {
            var nav = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b =>
                b.IsEffectivelyVisible && b.Classes.Contains("nav") && AutomationProperties.GetName(b) == text);
            Assert.True(nav != null, $"Missing button {text}");
            ClickAt(window, nav);
            return;
        }
        var point = label.TranslatePoint(new Point(3, 4), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Capture(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("LUMIO_CAPTURE_DIR") is { } dir)
            frame.Save(Path.Combine(dir, name + ".png"));
    }
}
