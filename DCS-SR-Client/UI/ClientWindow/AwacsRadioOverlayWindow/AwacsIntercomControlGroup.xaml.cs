using System;
using System.Windows;
using System.Windows.Controls;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow;

/// <summary>
///     Interaction logic for IntercomControlGroup.xaml
/// </summary>
public partial class IntercomControlGroup : UserControl
{
    private readonly ClientStateSingleton _clientStateSingleton = ClientStateSingleton.Instance;
    
    private bool _dragging;

    private bool _init = true;

    public IntercomControlGroup()
    {
        InitializeComponent();
    }

    public int RadioId { private get; set; }

    private void RadioSelectSwitch(object sender, RoutedEventArgs e)
    {
        var currentRadio = _clientStateSingleton.DcsPlayerRadioInfo.radios[RadioId];

        if (currentRadio.modulation != Modulation.DISABLED)
            if (_clientStateSingleton.DcsPlayerRadioInfo.control ==
                DCSPlayerRadioInfo.RadioSwitchControls.HOTAS)
                _clientStateSingleton.DcsPlayerRadioInfo.selected = (short)RadioId;
    }

    private void RadioVolume_DragStarted(object sender, RoutedEventArgs e)
    {
        _dragging = true;
    }


    private void RadioVolume_DragCompleted(object sender, RoutedEventArgs e)
    {
        var currentRadio = _clientStateSingleton.DcsPlayerRadioInfo.radios[RadioId];

        if (currentRadio.modulation != Modulation.DISABLED)
            if (currentRadio.volMode == DCSRadio.VolumeMode.OVERLAY)
            {
                var clientRadio = _clientStateSingleton.DcsPlayerRadioInfo.radios[RadioId];

                clientRadio.volume = (float)RadioVolume.Value / 100.0f;
            }

        _dragging = false;
    }

    internal void RepaintRadioStatus()
    {
        var dcsPlayerRadioInfo = _clientStateSingleton.DcsPlayerRadioInfo;

        if (!_clientStateSingleton.IsConnected || dcsPlayerRadioInfo == null || !dcsPlayerRadioInfo.IsCurrent())
        {
            RadioActive.Fill = Brushes.Disabled;

            RadioVolume.IsEnabled = false;

            //reset dragging just incase
            _dragging = false;

            IntercomNumberSpinner.IsEnabled = false;
        }
        else
        {
            var currentRadio = dcsPlayerRadioInfo.radios[RadioId];
            if (currentRadio.IsReceiving)
            {
                RadioActive.Fill = Brushes.Receiving;
            }
            // The intercom can also be sending without being selected: with its own key, or an open microphone.
            else if (RadioId == dcsPlayerRadioInfo.selected || currentRadio.IsSending)
            {
                if (currentRadio.IsSending)
                    RadioActive.Fill = Brushes.Transmitting;
                else
                    RadioActive.Fill = Brushes.Selected;
            }
            else
            {
                if (currentRadio.simul && dcsPlayerRadioInfo.simultaneousTransmission)
                    // if (transmitting.IsSending)
                    // {
                    //     RadioActive.Fill = new SolidColorBrush(Colors.LightBlue);
                    // }
                    // else
                    // {
                    RadioActive.Fill = Brushes.SelectedSimultaneous;
                // }
                else
                    RadioActive.Fill = Brushes.Idle;
            }


            if (currentRadio.modulation == Modulation.INTERCOM) //intercom
            {
                RadioLabel.Text = Properties.Resources.OverlayIntercom;

                RadioVolume.IsEnabled = currentRadio.volMode == DCSRadio.VolumeMode.OVERLAY;

                if (dcsPlayerRadioInfo.unitId >= DCSPlayerRadioInfo.UnitIdOffset)
                {
                    IntercomNumberSpinner.IsEnabled = true;
                    IntercomNumberSpinner.Value = _clientStateSingleton.IntercomOffset;
                }
                else
                {
                    IntercomNumberSpinner.IsEnabled = false;
                    IntercomNumberSpinner.Value = 1;
                    _clientStateSingleton.IntercomOffset = 1;
                }
            }
            else
            {
                RadioLabel.Text = Properties.Resources.OverlayNoIntercom;
                RadioActive.Fill = Brushes.Disabled;
                RadioVolume.IsEnabled = false;
                IntercomNumberSpinner.Value = 1;
                IntercomNumberSpinner.IsEnabled = false;
                _clientStateSingleton.IntercomOffset = 1;
            }

            if (_dragging == false) RadioVolume.Value = currentRadio.volume * 100.0;
        }
    }

    private void IntercomNumber_SpinnerChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_init)
        {
            //ignore
            _init = false;
            return;
        }

        RadioHelper.SetIntercom((int)IntercomNumberSpinner.Value);
    }
}