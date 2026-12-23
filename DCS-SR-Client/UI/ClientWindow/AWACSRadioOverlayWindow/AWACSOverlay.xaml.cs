using System;
using System.ComponentModel;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using SRS.Client.ViewModels.Overlays;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AWACSRadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioOverlayWindow.xaml
/// </summary>
public partial class AwaRadioOverlayWindow : OverlayWindow
{
    private readonly AWACSOverlayViewModel _radios = new(CurrentClient.Session, TranslatedOverlayWords.Get());

    public AwaRadioOverlayWindow()
    {
        DataContext = _radios;
        InitializeComponent();

        Left = Settings.Current.AWACSX;
        Top = Settings.Current.AWACSY;

        AspectRatio = MinWidth / MinHeight;

        windowOpacitySlider.Value = Opacity;

        Start();
    }

    public override void Refresh()
    {
        _radios.Refresh();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        Settings.Update(s => s with { AWACSX = Left, AWACSY = Top });

        base.OnClosing(e);

        _radios.Close();
    }

    protected override double Scale(double width, double height)
    {
        return Math.Max(width, height);
    }
}
