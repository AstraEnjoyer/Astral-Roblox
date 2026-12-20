using Astral.Core;
using Astral.Desktop.ViewModels;

namespace Astral.Tests;

public class StatisticsTests : Fixture
{
    private sealed class Clock : TimeProvider
    {
        public long Seconds;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 3, 1, 23, 59, 30, TimeSpan.Zero).AddSeconds(Seconds);
    }

    [Fact]
    public void SessionCrossesMidnightAndWeekWithoutDoubleCounting()
    {
        var clock = new Clock();
        var model = new MainViewModel(Store, PlayerService, clock: clock) { Page = Section.Statistics, TrackTime = true };
        model.UpdateClock(true);
        clock.Seconds = 45;
        model.UpdateClock(true);
        Assert.Equal("0h 00m 15s", model.TodayTime);
        Assert.Equal("0h 00m 15s", model.WeekTotal);
        clock.Seconds = 65;
        model.UpdateClock(true);
        Assert.Equal(65, Store.Load().Tools.Seconds);
        clock.Seconds = 80;
        model.UpdateClock(false);
        var saved = Store.Load().Tools;
        Assert.Equal(80, saved.Seconds);
        Assert.Equal(30, saved.DailySeconds[new DateOnly(2026, 3, 1)]);
        Assert.Equal(50, saved.DailySeconds[new DateOnly(2026, 3, 2)]);
        model.PreviousWeekCommand.Execute(null);
        Assert.Equal("0h 00m 30s", model.WeekTotal);
        Assert.Equal("30s", model.WeekDays.Last().Value);
        model.NextWeekCommand.Execute(null);
        Assert.Equal("0h 00m 50s", model.WeekTotal);
        model.TrackTime = false;
        model.UpdateClock(true);
        clock.Seconds += 150;
        model.UpdateClock(false);
        Assert.Equal("0h 01m 20s", model.TotalTime);
        model.ResetTimeCommand.Execute(null);
        Assert.Empty(Store.Load().Tools.DailySeconds);
        Assert.Equal("0h 00m 00s", model.WeekTotal);
        Assert.Equal(0, Store.Load().Tools.Seconds);
    }

    [Fact]
    public void OldTotalsStayUndatedAndDailyHistoryStaysLocal()
    {
        var settings = Store.Load();
        Store.Save(settings with { Tools = settings.Tools with { Seconds = 3600 } });
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Statistics };
        Assert.Equal("1h 00m 00s", model.TotalTime);
        Assert.Empty(model.Calendar);
        var current = Store.Load();
        current.Tools.DailySeconds.Add(new DateOnly(2026, 3, 2), 300);
        var path = Path.Combine(Root, "export.json");
        PreferenceStore.Export(path, current);
        Assert.DoesNotContain("2026-03-02", File.ReadAllText(path));
        Assert.Equal(current.Tools.DailySeconds, PreferenceStore.Import(path, current).Tools.DailySeconds);
    }
}
