using CommunityToolkit.Mvvm.ComponentModel;
using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;

namespace InputVisualizer.App.ViewModels;

/// <summary>One axis row: its name, current value and the history its graph draws.</summary>
public sealed partial class AxisViewModel(AxisDescriptor axis, AxisHistory history) : ObservableObject
{
    public string Name { get; } = axis.Name;
    public AxisHistory History { get; } = history;
    public string RangeText { get; } = $"{axis.Name}: logical range {axis.Min} to {axis.Max}, {axis.BitSize} bits";

    /// <summary>0 at the minimum, 1 at the maximum.</summary>
    [ObservableProperty]
    private double _position;

    [ObservableProperty]
    private string _valueText = "–";

    [ObservableProperty]
    private string _percentText = "";

    public void Update(ControllerSnapshot snapshot, int index)
    {
        if (!snapshot.AxisHasValue[index])
            return;
        Position = snapshot.AxisPositions[index];
        ValueText = snapshot.AxisValues[index].ToString();
        PercentText = $"{snapshot.AxisPositions[index] * 100:0.0} %";
    }
}

/// <summary>One button face.</summary>
public sealed partial class ButtonViewModel(ButtonDescriptor button) : ObservableObject
{
    public string Label { get; } = button.Label;
    public string Name { get; } = button.Name;

    [ObservableProperty]
    private bool _isPressed;
}

/// <summary>One hat switch, shown as a compass.</summary>
public sealed partial class HatViewModel(HatDescriptor hat) : ObservableObject
{
    public string Name { get; } = hat.Name;

    [ObservableProperty]
    private double _angle;

    [ObservableProperty]
    private bool _isCentred = true;

    [ObservableProperty]
    private string _directionText = HatDirection.ToText(null);

    public void Update(int? angle)
    {
        IsCentred = angle is null;
        if (angle is not null)
            Angle = angle.Value;
        DirectionText = HatDirection.ToText(angle);
    }
}
