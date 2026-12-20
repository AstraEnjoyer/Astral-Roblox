using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

public sealed record PlayDay(string Label, string Value, string Detail, double BarHeight, bool Today);

public sealed partial class MainViewModel
{
    private readonly TimeProvider _clock;
    private long? _sessionStart;
    private long _credited;
    private int _weekOffset;
    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
    private TimeSpan SessionElapsed => _sessionStart is long start ? _clock.GetElapsedTime(start) : TimeSpan.Zero;
    private long SessionSeconds => SessionElapsed.Ticks / TimeSpan.TicksPerSecond;
    private long _todayAtRefresh, _weekAtRefresh, _sessionAtRefresh;

    // Align each tick to the session clock, even after a delayed frame or a trip to the tray.
    public TimeSpan? NextSessionTick => Page == Section.Statistics && !ViewingGame && _sessionStart.HasValue
        ? TimeSpan.FromMilliseconds(1000 - SessionElapsed.Milliseconds)
        : null;

    public void RefreshSessionDisplay()
    {
        OnPropertyChanged(nameof(SessionTime));
        OnPropertyChanged(nameof(TotalTime));
        if (Page != Section.Statistics) return;
        if (CalendarEnd != Today || SessionSeconds < _sessionAtRefresh)
        {
            ShowWeek(_weekOffset);
            return;
        }
        // Update just the text between the slower chart refreshes.
        var delta = SessionSeconds - _sessionAtRefresh;
        TodayTime = Duration(_todayAtRefresh + delta);
        if (_weekOffset == 0) WeekTotal = Duration(_weekAtRefresh + delta);
    }

    private static string Duration(long seconds) => $"{seconds / 3600}h {seconds / 60 % 60:00}m {seconds % 60:00}s";
    public string SessionTime => Duration(SessionSeconds);
    public string TotalTime => Duration(Tools.Seconds + SessionSeconds - _credited);

    [ObservableProperty] private string _todayTime = "";
    [ObservableProperty] private string _weekRange = "";
    [ObservableProperty] private string _weekTotal = "";
    [ObservableProperty] private PlayDay[] _weekDays = [];
    [ObservableProperty] private IReadOnlyDictionary<DateOnly, long> _calendar = new Dictionary<DateOnly, long>();
    [ObservableProperty] private DateOnly _calendarEnd;
    [ObservableProperty] private bool _canAdvanceWeek;

    public bool TrackTime
    {
        get => Tools.TrackTime;
        set
        {
            if (value == TrackTime) return;
            if (!value) UpdateClock(false);
            if (!SaveTools(Tools with { TrackTime = value })) return;
            UpdateClock(Running);
            OnPropertyChanged();
        }
    }

    // Measure elapsed time monotonically, then split the uncredited interval at local midnights.
    private Dictionary<DateOnly, long> WithElapsed(long seconds)
    {
        var days = new Dictionary<DateOnly, long>(Tools.DailySeconds);
        var end = _clock.GetUtcNow();
        while (seconds > 0)
        {
            var local = TimeZoneInfo.ConvertTime(end.AddSeconds(-1), _clock.LocalTimeZone);
            var date = DateOnly.FromDateTime(local.DateTime);
            var midnight = new DateTimeOffset(local.Date, _clock.LocalTimeZone.GetUtcOffset(local.Date));
            var portion = Math.Clamp((long)(end - midnight).TotalSeconds, 1, seconds);
            days[date] = days.GetValueOrDefault(date) + portion;
            end = end.AddSeconds(-portion);
            seconds -= portion;
        }
        return days;
    }

    public void UpdateClock(bool running)
    {
        var previousStart = _sessionStart;
        if (TrackTime && running) _sessionStart ??= _clock.GetTimestamp();
        var seconds = SessionSeconds;
        var delta = seconds - _credited;
        if (delta > 0 && (!running || delta >= 60) &&
            SaveTools(Tools with { Seconds = Tools.Seconds + delta, DailySeconds = WithElapsed(delta) }))
            _credited = seconds;
        if (!running || !TrackTime)
        {
            _sessionStart = null;
            _credited = 0;
        }
        if (Page == Section.Statistics && (delta > 0 || CalendarEnd != Today || !running))
            ShowWeek(_weekOffset);
        RefreshSessionDisplay();
        if (previousStart != _sessionStart) OnPropertyChanged(nameof(NextSessionTick));
    }

    [RelayCommand] private void SelectWeek(DateOnly day)
    {
        var today = Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        ShowWeek((int)Math.Floor((day.DayNumber - monday.DayNumber) / 7d));
    }

    [RelayCommand] private void PreviousWeek() => ShowWeek(_weekOffset - 1);
    [RelayCommand] private void NextWeek() => ShowWeek(Math.Min(0, _weekOffset + 1));
    [RelayCommand] private void CurrentWeek() => ShowWeek(0);

    private void ShowWeek(int offset)
    {
        _weekOffset = offset;
        CanAdvanceWeek = offset < 0;
        var today = Today;
        CalendarEnd = today;
        var monday = today.AddDays(offset * 7 - ((int)today.DayOfWeek + 6) % 7);
        _sessionAtRefresh = SessionSeconds;
        var days = WithElapsed(_sessionAtRefresh - _credited);
        Calendar = days;
        _todayAtRefresh = days.GetValueOrDefault(today);
        TodayTime = Duration(_todayAtRefresh);
        WeekRange = $"{monday:MMM d} – {monday.AddDays(6):MMM d, yyyy}";
        var week = Enumerable.Range(0, 7).Select(i => monday.AddDays(i)).ToArray();
        var peak = Math.Max(60, week.Max(day => days.GetValueOrDefault(day)));
        _weekAtRefresh = week.Sum(day => days.GetValueOrDefault(day));
        WeekTotal = Duration(_weekAtRefresh);
        WeekDays = week.Select(day =>
        {
            var value = days.GetValueOrDefault(day);
            var label = value switch
            {
                0 => "–", < 60 => $"{value}s", < 3600 => $"{value / 60}m",
                _ => $"{value / 3600}h {value / 60 % 60}m"
            };
            return new PlayDay(day.ToString("ddd"), label, $"{day:ddd, MMM d} · {Duration(value)}",
                value == 0 ? 0 : Math.Max(4, 96d * value / peak), day == today);
        }).ToArray();
    }

    [RelayCommand] private void ResetTime()
    {
        if (!SaveTools(Tools with { Seconds = 0, DailySeconds = [] })) return;
        _sessionStart = null;
        _credited = 0;
        UpdateClock(Running);
        ShowWeek(0);
    }
}
