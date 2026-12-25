using System;
using System.ComponentModel;
using SRS.Client.ViewModels.Overlays;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;

namespace SRS.Client.WPF.UI.ClientWindow.AWACSRadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioOverlayWindow.xaml
/// </summary>
public partial class AwaRadioOverlayWindow : OverlayWindow
{
    private readonly AWACSOverlayViewModel _radios;

    public AwaRadioOverlayWindow(ClientSession session, IDialogs dialogs)
    {
        Settings = AppSettings.In(session.Settings);
        _radios = new AWACSOverlayViewModel(session, TranslatedOverlayWords.Get(), dialogs);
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
