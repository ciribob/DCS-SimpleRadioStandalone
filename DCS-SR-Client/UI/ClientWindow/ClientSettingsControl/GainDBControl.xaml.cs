using System.Windows;
using System.Windows.Controls;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientSettingsControl;

/// <summary>
///     Interaction logic for GainDBControl.xaml
/// </summary>
public partial class GainDBControl : UserControl
{
    public static readonly DependencyProperty GainSliderDependencyProperty =
        DependencyProperty.Register("GainDBValue", typeof(float), typeof(GainDBControl),
            new FrameworkPropertyMetadata((float)0)
        );

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(float), typeof(GainDBControl),
            new PropertyMetadata(-100f));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(float), typeof(GainDBControl),
            new PropertyMetadata(60f));

    public static readonly DependencyProperty TickFrequencyProperty =
        DependencyProperty.Register(nameof(TickFrequency), typeof(double), typeof(GainDBControl),
            new PropertyMetadata(10d));

    public GainDBControl()
    {
        InitializeComponent();
    }

    public float GainDBValue
    {
        set => SetValue(GainSliderDependencyProperty, value);
        get
        {
            var val = (float)GetValue(GainSliderDependencyProperty);
            return val;
        }
    }

    public float Minimum
    {
        get => (float)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public float Maximum
    {
        get => (float)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double TickFrequency
    {
        get => (double)GetValue(TickFrequencyProperty);
        set => SetValue(TickFrequencyProperty, value);
    }
}