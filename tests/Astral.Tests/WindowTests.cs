using Astral.Core;
using Astral.Desktop;
using Astral.Desktop.ViewModels;
using Astral.Desktop.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

[assembly: AvaloniaTestApplication(typeof(Astral.Tests.TestApp))]

namespace Astral.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class WindowTests : Fixture
{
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
            var pages = model.PrimaryPages.Concat(model.FooterPages).Select(item => item.Page).ToArray();
            Assert.Equal(Enum.GetValues<Section>().Length, pages.Length);
            Assert.Equal(Section.Home, pages.First());
            Assert.Equal(3, window.GetVisualDescendants().OfType<ThemePreview>().Count());
            foreach (var page in pages)
            {
                Assert.Equal($"Preview · {page}", title.Text);
                Capture(window, $"preview-{page}");
                ClickControl(window, "Next preview");
                Assert.True(model.Settings);
            }
            Assert.Equal("Preview · Home", title.Text);
            ClickControl(window, "Previous preview");
            Assert.Equal($"Preview · {pages.Last()}", title.Text);
            Click(window, "Home");
            Click(window, "Settings");
            Assert.Equal("Preview · Home", title.Text);

            ClickControl(window, "Background artwork");
            Assert.True(model.Artwork);
            Assert.False(model.LightSelected || model.DarkSelected || model.SystemSelected);
            foreach (var theme in new[] { Appearance.Dark, Appearance.System, Appearance.Light })
            {
                ClickControl(window, $"{theme} theme");
                Assert.False(model.Artwork);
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
            Click(window, "Activity");
            Capture(window, "activity");
            Click(window, "Settings");
            Capture(window, "settings");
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
    public void KeyboardSearchAndArtwork()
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
            ClickControl(window, "Background artwork");
            Assert.True(model.Artwork);
            Capture(window, "appearance");
            Click(window, "Home");
            Capture(window, "art");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("no result here");
            Assert.True(model.Search.Empty);
            Press(window, PhysicalKey.Escape);
            Assert.False(model.Search.IsOpen);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("pizza");
            Press(window, PhysicalKey.Enter);
            Assert.Equal(192800L, PlayerService.OpenedPlace);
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
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        await model.PollAsync(true, default);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "recent");
            Click(window, "Place 123456");
            Assert.Equal(123456, PlayerService.OpenedPlace);
            ClickControl(window, "Search");
            Assert.True(model.Search.IsOpen);
            var results = window.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible).ToArray();
            ClickAt(window, results[1]);
            Assert.True(model.Profiles);
            Assert.False(model.Search.IsOpen);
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

    private static void ClickAt(Window window, Control control)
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
        Assert.True(label != null, $"Missing button {text}");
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
        if (Environment.GetEnvironmentVariable("ASTRAL_CAPTURE_DIR") is { } dir)
            frame.Save(Path.Combine(dir, name + ".png"));
    }
}
