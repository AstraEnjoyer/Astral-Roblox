using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Astral.Desktop.Views;

/// <summary>Preview every drag position, but persist a single change on release.</summary>
public sealed class Scrubber : Slider
{
    protected override Type StyleKeyOverride => typeof(Slider);
    public static readonly StyledProperty<double> SettingProperty =
        AvaloniaProperty.Register<Scrubber, double>(nameof(Setting), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<string[]?> LabelsProperty =
        AvaloniaProperty.Register<Scrubber, string[]?>(nameof(Labels));
    public static readonly StyledProperty<string> ReadoutProperty =
        AvaloniaProperty.Register<Scrubber, string>(nameof(Readout), "");
    public double Setting { get => GetValue(SettingProperty); set => SetValue(SettingProperty, value); }
    public string[]? Labels { get => GetValue(LabelsProperty); set => SetValue(LabelsProperty, value); }
    public string Readout { get => GetValue(ReadoutProperty); private set => SetValue(ReadoutProperty, value); }
    public string Suffix { get; set; } = "";
    public static readonly StyledProperty<string?> ZeroLabelProperty = AvaloniaProperty.Register<Scrubber, string?>(nameof(ZeroLabel));
    public string? ZeroLabel { get => GetValue(ZeroLabelProperty); set => SetValue(ZeroLabelProperty, value); }
    private bool _tracking, _syncing;

    public Scrubber()
    {
        IsSnapToTickEnabled = true;
        SmallChange = TickFrequency = 1;
        AddHandler(PointerPressedEvent, (_, e) => _tracking = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed,
            RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, (_, _) => Finish(), RoutingStrategies.Tunnel, true);
        AddHandler(PointerCaptureLostEvent, (_, _) => Finish(), RoutingStrategies.Bubble, true);
        Loaded += (_, _) => Sync();
        Unloaded += (_, _) => Finish();
    }

    private void Finish()
    {
        if (!_tracking) return;
        _tracking = false;
        SetCurrentValue(SettingProperty, Value);
    }

    private void Sync()
    {
        _syncing = true;
        try { Value = Setting; UpdateLabel(); }
        finally { _syncing = false; }
    }

    private void UpdateLabel()
    {
        Readout = Labels?.ElementAtOrDefault((int)Math.Round(Value))
            ?? (Value == 0 && ZeroLabel != null ? ZeroLabel : Value.ToString("0.###", CultureInfo.CurrentCulture) + Suffix);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SettingProperty) Sync();
        if (change.Property == LabelsProperty || change.Property == ZeroLabelProperty) UpdateLabel();
        if (change.Property != ValueProperty) return;
        UpdateLabel();
        if (!_syncing && !_tracking && IsLoaded) SetCurrentValue(SettingProperty, Value);
    }
}
