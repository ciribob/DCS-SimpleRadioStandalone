using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;

namespace SRS.Client.Avalonia;

/// <summary>
///     A slider with words below it. It only changes the value when the user moves it: a value from the file that is beyond
///     the ends stays as it is.
/// </summary>
public sealed class SettingSlider : UserControl
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<SettingSlider, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> MiddleProperty =
        AvaloniaProperty.Register<SettingSlider, string?>(nameof(Middle));

    private readonly TextBlock _left = Caption(HorizontalAlignment.Left);
    private readonly TextBlock _middle = Caption(HorizontalAlignment.Center);
    private readonly TextBlock _right = Caption(HorizontalAlignment.Right);
    private readonly Slider _slider = new() { IsSnapToTickEnabled = true };
    private bool _isShowing;

    public SettingSlider()
    {
        Margin = new Thickness(10, 3);
        Content = new StackPanel { Children = { _slider, new Panel { Children = { _left, _middle, _right } } } };
        _slider.ValueChanged += (_, e) =>
        {
            if (!_isShowing) SetCurrentValue(ValueProperty, e.NewValue);
        };
    }

    public double Minimum
    {
        get => _slider.Minimum;
        set => Show(() =>
        {
            _slider.Maximum = Math.Max(_slider.Maximum, value); // never below the minimum, not even in between
            _slider.Minimum = value;
        });
    }

    public double Maximum
    {
        get => _slider.Maximum;
        set => Show(() => _slider.Maximum = value);
    }

    public double TickFrequency
    {
        get => _slider.TickFrequency;
        set => Show(() => _slider.TickFrequency = value);
    }

    public double SmallChange
    {
        get => _slider.SmallChange;
        set => _slider.SmallChange = value;
    }

    public double LargeChange
    {
        get => _slider.LargeChange;
        set => _slider.LargeChange = value;
    }

    public string? Left
    {
        get => _left.Text;
        set => _left.Text = value;
    }

    public string? Middle
    {
        get => GetValue(MiddleProperty);
        set => SetValue(MiddleProperty, value);
    }

    public string? Right
    {
        get => _right.Text;
        set => _right.Text = value;
    }

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty) Show(() => { });
        else if (change.Property == MiddleProperty) _middle.Text = Middle;
    }

    private void Show(Action change)
    {
        _isShowing = true;
        change();
        _slider.Value = Value;
        var ticks = (_slider.Maximum - _slider.Minimum) / _slider.TickFrequency;
        _slider.TickPlacement = ticks <= 40 ? TickPlacement.BottomRight : TickPlacement.None;
        _isShowing = false;
    }

    private static TextBlock Caption(HorizontalAlignment side)
    {
        return new TextBlock { FontSize = 10, HorizontalAlignment = side };
    }
}
