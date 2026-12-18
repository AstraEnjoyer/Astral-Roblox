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
    private bool Samples => spec.Name == "FIntDebugForceMSAASamples";
    private bool Fps => spec.Name == "FramerateCap";
    private static readonly string[] SampleValues = ["0", "1", "2", "4", "8"];
    public string[]? Labels => Samples ? SampleValues : null;
    public string? FirstLabel => Fps ? "Auto" : spec.Min == .001m ? "0.001" : null;
    public double Lower => (double)decimal.Truncate(Math.Max(0, spec.Min));
    public double Upper => Samples ? SampleValues.Length - 1 : (double)spec.Max;
    public double Step => (double)spec.Step;
    public double Position
    {
        get => Samples ? Array.IndexOf(SampleValues, _last) : Math.Max(0, (double)(Number ?? 0));
        set
        {
            if (!Enabled || Spec.Boolean) return;
            if (Samples) Set(SampleValues[Math.Clamp((int)Math.Round(value), 0, SampleValues.Length - 1)]);
            else Number = Fps && value == 0 ? -1 : Math.Max(spec.Min, (decimal)value);
        }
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
        OnPropertyChanged(nameof(Position));
    }
}
