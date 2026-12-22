using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Lumio.Desktop.ViewModels;
using Lumio.Desktop.Views;

namespace Lumio.Tests;

public sealed class StartupTests : Fixture
{
    [AvaloniaFact]
    public void HomeLeavesHiddenPagesEmptyAndEachVisitReusesItsControls()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var pages = window.Pages.GetLogicalDescendants().OfType<UserControl>().ToArray();
            (Section Section, UserControl Page)[] deferred =
            [
                (Section.Settings, window.PreferencesView),
                (Section.Profiles, pages.OfType<ProfilePage>().Single()),
                (Section.Graphics, pages.OfType<GraphicsOptions>().Single()),
                (Section.Activity, pages.OfType<ActivityPage>().Single())
            ];
            Assert.All(deferred, item => Assert.Null(item.Page.Content));
            Assert.Null(window.ExperienceView.Content);

            foreach (var (section, page) in deferred)
            {
                model.NavigateCommand.Execute(section);
                var content = Assert.IsAssignableFrom<Control>(page.Content);
                model.NavigateCommand.Execute(Section.Home);
                model.NavigateCommand.Execute(section);
                Assert.Same(content, page.Content);
            }

            model.NavigateCommand.Execute(Section.Home);
            Assert.Null(window.ExperienceView.Content);
            var card = model.Browse.Catalog.First();
            card.Open.Execute(null);
            var details = Assert.IsAssignableFrom<Control>(window.ExperienceView.Content);
            model.CloseExperience();
            model.Browse.Catalog.Last().Open.Execute(null);
            Assert.Same(details, window.ExperienceView.Content);
            Assert.Same(model.Experience, window.ExperienceView.DataContext);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SettingsSelectedBeforeShowLoadsWithSavedValues()
    {
        var model = new MainViewModel(Store, PlayerService)
        {
            ReducedMotion = true, MotionBlur = 42, Backdrop = 2, AcrylicStrength = 63, Page = Section.Settings
        };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(42, window.PreferencesView.MotionSlider.Value);
            Assert.Equal(63, window.PreferencesView.BlurSlider.Value);
            Assert.NotEmpty(window.PreferencesView.Fonts.Items);
            Assert.Null(window.ExperienceView.Content);
        }
        finally { window.Close(); }
    }
}
