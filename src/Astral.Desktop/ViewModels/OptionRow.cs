using System.Globalization;
using Astral.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Astral.Desktop.ViewModels;

public sealed record OptionGroup(string Title, OptionRow[] Rows);

public sealed class OptionRow(OptionSpec spec, string? current, string? fallback, Func<string?, bool> save) : ObservableObject
{
    private string? _value = current;
    private string _last = current ?? fallback ?? spec.Default;
    public OptionSpec Spec => spec;
    public string Hint => spec.Name == "FramerateCap" ? "1–1000 FPS or −1 for the client default" :
        fallback == null ? spec.Name : $"{spec.Name}   ·   Graphics supplies {fallback}";
    public string Unmanaged => fallback == null ? "Default" : "From Graphics";
    public bool Samples => spec.Name == "FIntDebugForceMSAASamples";
    public bool Numeric => !Samples && !Spec.Boolean;
    public string[] SampleChoices { get; } = ["0", "1", "2", "4", "8"];
    public string Sample
    {
        get => _last;
        set { if (Samples && Enabled && value != null) Set(value); }
    }
    public bool Enabled
    {
        get => _value != null;
        set => Set(value ? _last : null);
    }
    public bool State
    {
        get => spec.Boolean && bool.Parse(_last);
        set { if (Enabled && spec.Boolean) Set(value.ToString()); }
    }
    public string StateLabel => State ? "On" : "Off";
    public decimal? Number
    {
        get => spec.Boolean ? 0 : decimal.Parse(_last, CultureInfo.InvariantCulture);
        set { if (Enabled && !spec.Boolean && value.HasValue) Set(value.Value.ToString(CultureInfo.InvariantCulture)); }
    }

    private void Set(string? value)
    {
        if (_value == value) return;
        if (save(value))
        {
            _value = value;
            if (value != null) _last = value;
        }
        OnPropertyChanged(nameof(Enabled));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateLabel));
        OnPropertyChanged(nameof(Number));
        OnPropertyChanged(nameof(Sample));
    }
}
