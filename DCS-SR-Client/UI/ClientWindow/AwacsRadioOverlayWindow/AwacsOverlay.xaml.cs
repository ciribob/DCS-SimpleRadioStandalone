using System;
using System.ComponentModel;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioOverlayWindow.xaml
/// </summary>
public partial class AwaRadioOverlayWindow : OverlayWindow
{
    private readonly AwacsOverlayViewModel _radios = new(CurrentClient.Session, TranslatedOverlayWords.Get());

    public AwaRadioOverlayWindow()
    {
        DataContext = _radios;
        InitializeComponent();

        Left = Settings.Current.AwacsX;
        Top = Settings.Current.AwacsY;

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
        Settings.Update(s => s with { AwacsX = Left, AwacsY = Top });

        base.OnClosing(e);

        _radios.Close();
    }

    protected override double Scale(double width, double height)
    {
        return Math.Max(width, height);
    }
}
