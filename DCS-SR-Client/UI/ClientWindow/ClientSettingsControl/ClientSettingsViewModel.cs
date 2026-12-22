using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientSettingsControl.Model;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow.PresetChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.Win32;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientSettingsControl;

public class ClientSettingsViewModel : PropertyChangedBaseClass, IHandle<NewUnitEnteredMessage>
{
    private readonly ClientSettingsStore _globalSettings;
    private static readonly ProfileSettings DefaultProfile = new();
    private readonly Logger Logger = LogManager.GetCurrentClassLogger();


    public ClientSettingsViewModel(ClientSettingsStore settings)
    {
        _globalSettings = settings;

        SetSRSPathCommand = new DelegateCommand(() =>
        {
            DirectoryInfo di = new DirectoryInfo(Directory.GetCurrentDirectory());
            Registry.SetValue("HKEY_CURRENT_USER\\SOFTWARE\\DCS-SR-Standalone", "SRPathStandalone",
                di.Parent);

            MessageBox.Show(Application.Current.MainWindow,
                Resources.MsgBoxSetSRSPathText + di.Parent,
                Resources.MsgBoxSetSRSPath,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        });
        ResetOverlayCommand = new DelegateCommand(() =>
        {
            EventBus.Instance.PublishOnUIThreadAsync(new CloseRadioOverlayMessage());

            _globalSettings.Update(s => s with { RadioX = 300, RadioY = 300, RadioWidth = 122, RadioHeight = 270, RadioOpacity = 1.0 });
        });

        CreateProfileCommand = new DelegateCommand(() =>
        {
            var inputProfileWindow = new InputProfileWindow.InputProfileWindow(name =>
            {
                if (name.Trim().Length > 0)
                {
                    _globalSettings.Profiles.Add(name);

                    NotifyPropertyChanged(nameof(AvailableProfiles));
                    ReloadSettings();
                }
            });
            inputProfileWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            inputProfileWindow.Owner = Application.Current.MainWindow;
            inputProfileWindow.ShowDialog();
        });

        CopyProfileCommand = new DelegateCommand(() =>
        {
            var current = _globalSettings.Profiles.SelectedName;
            var inputProfileWindow = new InputProfileWindow.InputProfileWindow(name =>
            {
                if (name.Trim().Length > 0)
                {
                    _globalSettings.Profiles.Copy(current, name);
                    NotifyPropertyChanged(nameof(AvailableProfiles));
                    ReloadSettings();
                }
            });
            inputProfileWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            inputProfileWindow.Owner = Application.Current.MainWindow;
            inputProfileWindow.ShowDialog();
        });

        RenameProfileCommand = new DelegateCommand(() =>
        {
            var current = _globalSettings.Profiles.SelectedName;
            if (current.Equals("default"))
            {
                MessageBox.Show(Application.Current.MainWindow,
                    "Cannot rename the default input!",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            else
            {
                var oldName = current;
                var inputProfileWindow = new InputProfileWindow.InputProfileWindow(name =>
                {
                    if (name.Trim().Length > 0)
                    {
                        _globalSettings.Profiles.Rename(oldName, name);
                        SelectedProfile = _globalSettings.Profiles.SelectedName;
                        NotifyPropertyChanged(nameof(AvailableProfiles));
                        ReloadSettings();
                    }
                }, true, oldName);
                inputProfileWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                inputProfileWindow.Owner = Application.Current.MainWindow;
                inputProfileWindow.ShowDialog();
            }
        });

        DeleteProfileCommand = new DelegateCommand(() =>
        {
            var current = _globalSettings.Profiles.SelectedName;

            if (current.Equals("default"))
            {
                MessageBox.Show(Application.Current.MainWindow,
                    "Cannot delete the default input!",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            else
            {
                var result = MessageBox.Show(Application.Current.MainWindow,
                    $"Are you sure you want to delete {current} ?",
                    "Confirmation",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    _globalSettings.Profiles.Remove(current);
                    SelectedProfile = _globalSettings.Profiles.SelectedName;
                    NotifyPropertyChanged(nameof(AvailableProfiles));
                    ReloadSettings();
                }
            }
        });

        EventBus.Instance.SubscribeOnUIThread(this);
    }

    public ICommand SetSRSPathCommand { get; set; }

    public ICommand ResetOverlayCommand { get; set; }

    public ICommand CreateProfileCommand { get; set; }
    public ICommand CopyProfileCommand { get; set; }
    public ICommand RenameProfileCommand { get; set; }
    public ICommand DeleteProfileCommand { get; set; }

    /**
         * Global Settings
         */

    public bool ExpandInputDevices
    {
        get => _globalSettings.Current.ExpandControls;
        set
        {
            _globalSettings.Update(s => s with { ExpandControls = value });
            NotifyPropertyChanged();
            MessageBox.Show(
                Resources.MsgBoxRestartExpandText,
                Resources.MsgBoxRestart, MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    public bool AutoConnectEnabled
    {
        get => _globalSettings.Current.AutoConnect;
        set
        {
            _globalSettings.Update(s => s with { AutoConnect = value });
            NotifyPropertyChanged();
        }
    }

    public bool AutoConnectPrompt
    {
        get => _globalSettings.Current.AutoConnectPrompt;
        set
        {
            _globalSettings.Update(s => s with { AutoConnectPrompt = value });
            NotifyPropertyChanged();
        }
    }

    public bool AutoConnectMismatchPrompt
    {
        get => _globalSettings.Current.AutoConnectMismatchPrompt;
        set
        {
            _globalSettings.Update(s => s with { AutoConnectMismatchPrompt = value });
            NotifyPropertyChanged();
        }
    }

    public bool RadioOverlayTaskbarItem
    {
        get => _globalSettings.Current.RadioOverlayTaskbarHide;
        set
        {
            _globalSettings.Update(s => s with { RadioOverlayTaskbarHide = value });
            NotifyPropertyChanged();
        }
    }

    public bool RefocusDCS
    {
        get => _globalSettings.Current.RefocusDCS;
        set
        {
            _globalSettings.Update(s => s with { RefocusDCS = value });
            NotifyPropertyChanged();
        }
    }

    public bool ShowTransmitterName
    {
        get => _globalSettings.Current.ShowTransmitterName;
        set
        {
            _globalSettings.Update(s => s with { ShowTransmitterName = value });
            NotifyPropertyChanged();
        }
    }

    public bool DisallowedAudioTone
    {
        get => _globalSettings.Current.DisallowedAudioTone;
        set
        {
            _globalSettings.Update(s => s with { DisallowedAudioTone = value });
            NotifyPropertyChanged();
        }
    }

    public bool DisableExpansionRadios
    {
        get => _globalSettings.Profiles.Current.DisableExpansionRadios;
        set
        {
            _globalSettings.Profiles.Update(s => s with { DisableExpansionRadios = value });
            NotifyPropertyChanged();
        }
    }

    public bool DarkModeEnabled
    {
        get => _globalSettings.Current.DarkMode;
        set
        {
            _globalSettings.Update(s => s with { DarkMode = value });
            ThemeHelper.ApplyTheme(value);
            NotifyPropertyChanged();
        }
    }

    public IReadOnlyList<ServerPresetConfiguration> ServerPresetConfigurations { get; } =
        Enum.GetValues<ServerPresetConfiguration>();

    public ServerPresetConfiguration SelectedServerPresetConfiguration
    {
        set
        {
            _globalSettings.Profiles.Update(s => s with { ServerPresets = value });
            NotifyPropertyChanged();
            EventBus.Instance.PublishOnUIThreadAsync(new ServerSettingsPresetsSettingChangedMessage());
        }
        get =>
            _globalSettings.Profiles.Current.ServerPresets;
    }

    public bool ServerEAMRadioPresetEnabled
    {
        get =>   _globalSettings.Profiles.Current.AllowServerEamRadioPreset;
        set
        {
            _globalSettings.Profiles.Update(s => s with { AllowServerEamRadioPreset = value });
            NotifyPropertyChanged();
        }
    }
    
    public bool InstructorModeEnabled
    {
        get =>   _globalSettings.Profiles.Current.InstructorMode;
        set
        {
            _globalSettings.Profiles.Update(s => s with { InstructorMode = value });
            NotifyPropertyChanged();
        }
    }
    
    public bool VOXEnabled
    {
        get => _globalSettings.Current.Vox;
        set
        {
            _globalSettings.Update(s => s with { Vox = value });
            NotifyPropertyChanged();
        }
    }

    public int VOXMinimimumTXTime
    {
        get => _globalSettings.Current.VoxMinimumTime;
        set
        {
            _globalSettings.Update(s => s with { VoxMinimumTime = value });
            NotifyPropertyChanged();
        }
    }


    public int VOXMode
    {
        get => _globalSettings.Current.VoxMode;
        set
        {
            _globalSettings.Update(s => s with { VoxMode = value });
            NotifyPropertyChanged();
        }
    }

    public double VOXMinimumRMS
    {
        get => _globalSettings.Current.VoxMinimumDb;
        set
        {
            _globalSettings.Update(s => s with { VoxMinimumDb = value });
            NotifyPropertyChanged();
        }
    }

    public bool AllowTransmissionsRecording
    {
        get => _globalSettings.Current.AllowRecording;
        set
        {
            _globalSettings.Update(s => s with { AllowRecording = value });
            NotifyPropertyChanged();
        }
    }

    public bool RecordTransmissions
    {
        get => _globalSettings.Current.RecordAudio;
        set
        {
            _globalSettings.Update(s => s with { RecordAudio = value });
            NotifyPropertyChanged();
        }
    }

    public int RecordingQuality
    {
        get => int.Parse(_globalSettings.Current.RecordingQuality.TrimStart('V'));
        set
        {
            _globalSettings.Update(s => s with { RecordingQuality = $"V{value}" });
            NotifyPropertyChanged();
        }
    }

    public bool SingleFileMixdown
    {
        get => _globalSettings.Current.SingleFileMixdown;
        set
        {
            _globalSettings.Update(s => s with { SingleFileMixdown = value });
            NotifyPropertyChanged();
        }
    }

    public IReadOnlyList<string> RecordingFormats => AudioRecordingManager.AvailableFormats;

    public string SelectedRecordingFormat
    {
        get => _globalSettings.Current.RecordingFormat;
        set
        {
            _globalSettings.Update(s => s with { RecordingFormat = value });
            NotifyPropertyChanged();
        }
    }

    public bool AutoSelectInputProfile
    {
        get => _globalSettings.Current.AutoSelectProfile;
        set
        {
            _globalSettings.Update(s => s with { AutoSelectProfile = value });
            NotifyPropertyChanged();
        }
    }

    public bool CheckForBetaUpdates
    {
        get => _globalSettings.Current.CheckForBetaUpdates;
        set
        {
            _globalSettings.Update(s => s with { CheckForBetaUpdates = value });
            NotifyPropertyChanged();
        }
    }

    public bool RequireAdminToggle
    {
        get => _globalSettings.Current.RequireAdmin;
        set
        {
            if (value)
            {
                var choice = MessageBox.Show(Application.Current.MainWindow,
                Resources.MsgBoxAdminText,
                Resources.MsgBoxAdmin, MessageBoxButton.YesNo, MessageBoxImage.Stop);

                if (choice != MessageBoxResult.Yes)
                {
                    value = false;
                }
            }
            _globalSettings.Update(s => s with { RequireAdmin = value });
            NotifyPropertyChanged();
        }
    }

    public bool VAICOMTXInhibitEnabled
    {
        get => _globalSettings.Current.VaicomTxInhibit;
        set
        {
            _globalSettings.Update(s => s with { VaicomTxInhibit = value });
            NotifyPropertyChanged();
        }
    }

    public bool AllowXInputController
    {
        get => _globalSettings.Current.AllowXInputController;
        set
        {
            MessageBox.Show(
                Resources.MsgBoxRestartXInputText,
                Resources.MsgBoxRestart, MessageBoxButton.OK,
                MessageBoxImage.Warning);
            _globalSettings.Update(s => s with { AllowXInputController = value });
            NotifyPropertyChanged();
        }
    }

    public bool MinimiseToTray
    {
        get => _globalSettings.Current.MinimiseToTray;
        set
        {
            _globalSettings.Update(s => s with { MinimiseToTray = value });
            NotifyPropertyChanged();
        }
    }

    public bool StartMinimised
    {
        get => _globalSettings.Current.StartMinimised;
        set
        {
            _globalSettings.Update(s => s with { StartMinimised = value });
            NotifyPropertyChanged();
        }
    }


    public bool MicDenoise
    {
        get => _globalSettings.Current.Denoise;
        set
        {
            _globalSettings.Update(s => s with { Denoise = value });
            NotifyPropertyChanged();
        }
    }

    #region Automatic Gain Control (Incoming Audio)
    public bool IncomingAudioAGC
    {
        get => _globalSettings.Current.IncomingAudioAgc;
        set
        {
            _globalSettings.Update(s => s with { IncomingAudioAgc = value });
            NotifyPropertyChanged();
        }
    }

    public int IncomingAudioAGCMaxDB
    {
        get => _globalSettings.Current.IncomingAudioAgcLevelMax;
        set
        {
            _globalSettings.Update(s => s with { IncomingAudioAgcLevelMax = value });
            NotifyPropertyChanged();
        }
    }

    public int IncomingAudioAGCTarget
    {
        get => _globalSettings.Current.IncomingAudioAgcTarget;
        set
        {
            _globalSettings.Update(s => s with { IncomingAudioAgcTarget = value });
            NotifyPropertyChanged();
        }
    }

    public bool IncomingAudioDenoise
    {
        get => _globalSettings.Current.IncomingAudioDenoise;
        set
        {
            _globalSettings.Update(s => s with { IncomingAudioDenoise = value });
            NotifyPropertyChanged();
        }
    }
#endregion Automatic Gain Control (Incoming Audio)

    public bool PlayConnectionSounds
    {
        get => _globalSettings.Current.PlayConnectionSounds;
        set
        {
            _globalSettings.Update(s => s with { PlayConnectionSounds = value });
            NotifyPropertyChanged();
        }
    }

    /**
         * Profile Settings
         */

    public bool RadioSwitchIsPTT
    {
        get => _globalSettings.Profiles.Current.RadioSwitchIsPtt;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioSwitchIsPtt = value });
            NotifyPropertyChanged();
        }
    }

    public bool AutoSelectChannel
    {
        get => _globalSettings.Profiles.Current.AutoSelectPresetChannel;
        set
        {
            _globalSettings.Profiles.Update(s => s with { AutoSelectPresetChannel = value });
            NotifyPropertyChanged();
        }
    }

    public float PTTReleaseDelay
    {
        get => _globalSettings.Profiles.Current.PttReleaseDelay;
        set
        {
            _globalSettings.Profiles.Update(s => s with { PttReleaseDelay = value });
            NotifyPropertyChanged();
        }
    }

    public float PTTStartDelay
    {
        get => _globalSettings.Profiles.Current.PttStartDelay;
        set
        {
            _globalSettings.Profiles.Update(s => s with { PttStartDelay = value });
            NotifyPropertyChanged();
        }
    }

    public bool RadioRxStart
    {
        get => _globalSettings.Profiles.Current.RadioRxStartEffect;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioRxStartEffect = value });
            NotifyPropertyChanged();
        }
    }

    public bool RadioRxEnd
    {
        get => _globalSettings.Profiles.Current.RadioRxEndEffect;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioRxEndEffect = value });
            NotifyPropertyChanged();
        }
    }

    public bool RadioTxStart
    {
        get => _globalSettings.Profiles.Current.RadioTxStartEffect;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioTxStartEffect = value });
            NotifyPropertyChanged();
        }
    }

    public bool RadioTxEnd
    {
        get => _globalSettings.Profiles.Current.RadioTxEndEffect;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioTxEndEffect = value });
            NotifyPropertyChanged();
        }
    }

    public bool AlwaysAllowHotasControls
    {
        get => _globalSettings.Profiles.Current.AlwaysAllowHotasControls;
        set
        {
            _globalSettings.Profiles.Update(s => s with { AlwaysAllowHotasControls = value });
            NotifyPropertyChanged();
        }
    }

    public bool AlwaysAllowTransponderOverlayControls
    {
        get => _globalSettings.Profiles.Current.AlwaysAllowTransponderOverlay;
        set
        {
            _globalSettings.Profiles.Update(s => s with { AlwaysAllowTransponderOverlay = value });
            NotifyPropertyChanged();
        }
    }

    public bool AllowDCSPTT
    {
        get => _globalSettings.Profiles.Current.AllowDCSPtt;
        set
        {
            _globalSettings.Profiles.Update(s => s with { AllowDCSPtt = value });
            NotifyPropertyChanged();
        }
    }

    public bool AllowRotaryIncrement
    {
        get => _globalSettings.Profiles.Current.RotaryStyleIncrement;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RotaryStyleIncrement = value });
            NotifyPropertyChanged();
        }
    }

    public bool RadioEncryptionEffectsToggle
    {
        get => _globalSettings.Profiles.Current.RadioEncryptionEffects;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioEncryptionEffects = value });
            NotifyPropertyChanged();
        }
    }

    public bool RadioMIDSToggle
    {
        get => _globalSettings.Profiles.Current.MidsRadioEffect;
        set
        {
            _globalSettings.Profiles.Update(s => s with { MidsRadioEffect = value });
            NotifyPropertyChanged();
        }
    }

    public bool HQEffectToggle
    {
        get => _globalSettings.Profiles.Current.HaveQuickTone;
        set
        {
            _globalSettings.Profiles.Update(s => s with { HaveQuickTone = value });
            NotifyPropertyChanged();
        }
    }


    public float HQEffectVolume
    {
        get =>
            (float)((_globalSettings.Profiles.Current.HaveQuickToneVolume
                     / DefaultProfile.HaveQuickToneVolume) * 100.0f);
        set
        {
            var orig = DefaultProfile.HaveQuickToneVolume;

            var vol = orig * (value / 100.0f);

            _globalSettings.Profiles.Update(s => s with { HaveQuickToneVolume = (float)vol });
            NotifyPropertyChanged();
        }
    }

    public bool AmbientEffectToggle
    {
        get => _globalSettings.Profiles.Current.AmbientCockpitNoise;
        set
        {
            _globalSettings.Profiles.Update(s => s with { AmbientCockpitNoise = value });
            NotifyPropertyChanged();
        }
    }

    public bool AmbientEffectIntercomToggle
    {
        get => _globalSettings.Profiles.Current.AmbientCockpitIntercomNoise;
        set
        {
            _globalSettings.Profiles.Update(s => s with { AmbientCockpitIntercomNoise = value });
            NotifyPropertyChanged();
        }
    }


    public float AmbientEffectVolume
    {
        get => (float)((_globalSettings.Profiles.Current.AmbientCockpitNoiseVolume
                        / DefaultProfile.AmbientCockpitNoiseVolume) * 100.0f);
        set
        {
            var orig = DefaultProfile.AmbientCockpitNoiseVolume;

            var vol = orig * (value / 100.0f);

            _globalSettings.Profiles.Update(s => s with { AmbientCockpitNoiseVolume = (float)vol });
            NotifyPropertyChanged();
        }
    }
/***
 *
 */
    public List<CachedAudioEffect> RadioTransmissionStart =>
        CachedAudioEffectProvider.Instance.RadioTransmissionStart;

    public CachedAudioEffect SelectedRadioTransmissionStartEffect
    {
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioStartSound = value.FileName });
            NotifyPropertyChanged();
        }
        get => CachedAudioEffectProvider.Instance.RadioStart(_globalSettings.Profiles.Current);
    }

    public List<CachedAudioEffect> RadioTransmissionEnd => CachedAudioEffectProvider.Instance.RadioTransmissionEnd;

    public CachedAudioEffect SelectedRadioTransmissionEndEffect
    {
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioEndSound = value.FileName });
            NotifyPropertyChanged();
        }
        get => CachedAudioEffectProvider.Instance.RadioEnd(_globalSettings.Profiles.Current);
    }
/***
 *
 */

/***
 *
 */
    public List<CachedAudioEffect> IntercomTransmissionStart =>
        CachedAudioEffectProvider.Instance.IntercomTransmissionStart;

    public CachedAudioEffect SelectedIntercomStartTransmitEffect
    {
        set
        {
            _globalSettings.Profiles.Update(s => s with { IntercomStartSound = value.FileName });
            NotifyPropertyChanged();
        }
        get => CachedAudioEffectProvider.Instance.IntercomStart(_globalSettings.Profiles.Current);
    }

    public List<CachedAudioEffect> IntercomTransmissionEnd =>
        CachedAudioEffectProvider.Instance.IntercomTransmissionEnd;

    public CachedAudioEffect SelectedIntercomEndTransmitEffect
    {
        set
        {
            _globalSettings.Profiles.Update(s => s with { IntercomEndSound = value.FileName });
            NotifyPropertyChanged();
        }
        get => CachedAudioEffectProvider.Instance.IntercomEnd(_globalSettings.Profiles.Current);
    }

    // Add the new float property for the slider (0-100%)
    public float RadioSoundEffectsRatio
    {
        get
        {
            float value = _globalSettings.Profiles.Current.RadioEffectsRatio;
            value = Math.Clamp(value, 0f, 1f);
            return value * 100f; // 0.0–1.0 → 0–100%
        }
        set
        {
            float clamped = Math.Clamp(value, 0f, 100f) / 100f; // 0–100% → 0.0–1.0
            _globalSettings.Profiles.Update(s => s with { RadioEffectsRatio = clamped });
            NotifyPropertyChanged();
        }
    }

    public bool RadioSoundEffectsClipping
    {
        get => _globalSettings.Profiles.Current.RadioEffectsClipping;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioEffectsClipping = value });
            NotifyPropertyChanged();
        }
    }

    public bool NATORadioToneToggle
    {
        get => _globalSettings.Profiles.Current.NatoTone;
        set
        {
            _globalSettings.Profiles.Update(s => s with { NatoTone = value });
            NotifyPropertyChanged();
        }
    }

    public double NATORadioToneVolume
    {
        get => _globalSettings.Profiles.Current.NatoToneVolume
            / DefaultProfile.NatoToneVolume * 100.0f;
        set
        {
            var orig = DefaultProfile.NatoToneVolume;
            var vol = orig * (value / 100.0f);

            _globalSettings.Profiles.Update(s => s with { NatoToneVolume = (float)vol });
            NotifyPropertyChanged();
        }
    }

    public bool BackgroundRadioNoiseToggle
    {
        get => _globalSettings.Profiles.Current.RadioBackgroundNoise;
        set
        {
            _globalSettings.Profiles.Update(s => s with { RadioBackgroundNoise = value });
            NotifyPropertyChanged();
        }
    }

    public bool PerRadioModelEffects
    {
        get => _globalSettings.Profiles.Current.PerRadioModelEffects;
        set
        {
            _globalSettings.Profiles.Update(s => s with { PerRadioModelEffects = value });
            NotifyPropertyChanged();
        }
    }

    public float NoiseGainDB
    {
        get => _globalSettings.Profiles.Current.NoiseGainDb;
        set
        {
            _globalSettings.Profiles.Update(s => s with { NoiseGainDb = value });
            NotifyPropertyChanged();
        }
    }

    public float HFNoiseGainDB
    {
        get => _globalSettings.Profiles.Current.HfNoiseGainDb;
        set
        {
            _globalSettings.Profiles.Update(s => s with { HfNoiseGainDb = value });
            NotifyPropertyChanged();
        }
    }


    /**
         * Radio Audio Balance
         */

    public float RadioChannel1
    {
        get => _globalSettings.Profiles.Current.Balance(1);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(1, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel2
    {
        get => _globalSettings.Profiles.Current.Balance(2);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(2, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel3
    {
        get => _globalSettings.Profiles.Current.Balance(3);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(3, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel4
    {
        get => _globalSettings.Profiles.Current.Balance(4);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(4, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel5
    {
        get => _globalSettings.Profiles.Current.Balance(5);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(5, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel6
    {
        get => _globalSettings.Profiles.Current.Balance(6);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(6, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel7
    {
        get => _globalSettings.Profiles.Current.Balance(7);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(7, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel8
    {
        get => _globalSettings.Profiles.Current.Balance(8);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(8, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel9
    {
        get => _globalSettings.Profiles.Current.Balance(9);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(9, value));
            NotifyPropertyChanged();
        }
    }

    public float RadioChannel10
    {
        get => _globalSettings.Profiles.Current.Balance(10);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(10, value));
            NotifyPropertyChanged();
        }
    }

    public float Intercom
    {
        get => _globalSettings.Profiles.Current.Balance(0);
        set
        {
            _globalSettings.Profiles.Update(s => s.WithBalance(0, value));
            NotifyPropertyChanged();
        }
    }

    public string SelectedProfile
    {
        set
        {
            if (value != null)
            {
                _globalSettings.Profiles.Select(value);
                ReloadSettings();
            }

            NotifyPropertyChanged();
        }
        get => _globalSettings.Profiles.SelectedName;
    }

    public IReadOnlyList<string> AvailableProfiles
    {
        set
        {
            //do nothing
        }
        get => _globalSettings.Profiles.Names;
    }


    public Task HandleAsync(NewUnitEnteredMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var seat = message.Seat;
            //Handle Aircraft Name - find matching profile and select if you can
            var name = Regex.Replace(message.Unit.Trim().ToLower(), "[^a-zA-Z0-9]", "");
            //add one to seat so seat_2 is copilot
            var nameSeat = $"_{seat + 1}";

            foreach (var profileName in _globalSettings.Profiles
                         .Names)
            {
                //find matching seat
                var splitName = profileName.Trim().ToLowerInvariant().Split('_')
                    .First();
                if (name.StartsWith(Regex.Replace(splitName, "[^a-zA-Z0-9]", "")) &&
                    profileName.Trim().EndsWith(nameSeat))
                {
                    SelectedProfile = profileName;
                    return Task.CompletedTask;
                }
            }

            foreach (var profileName in _globalSettings.Profiles
                         .Names)
            {
                //find matching seat
                if (name.StartsWith(Regex.Replace(profileName.Trim().ToLower(),
                        "[^a-zA-Z0-9_]", "")))
                {
                    SelectedProfile = profileName;
                    return Task.CompletedTask;
                }
            }

            SelectedProfile = "default";
        }
        catch (Exception)
        {
        }


        return Task.CompletedTask;
    }


    private void ReloadSettings()
    {
        NotifyPropertyChanged(nameof(AutoConnectEnabled));
        NotifyPropertyChanged(nameof(AutoConnectPrompt));
        NotifyPropertyChanged(nameof(AutoConnectMismatchPrompt));
        //ResetOverlayCommand
        NotifyPropertyChanged(nameof(RadioOverlayTaskbarItem));

        NotifyPropertyChanged(nameof(RefocusDCS));
        NotifyPropertyChanged(nameof(MinimiseToTray));
        NotifyPropertyChanged(nameof(StartMinimised));
        NotifyPropertyChanged(nameof(ShowTransmitterName));
        
        NotifyPropertyChanged(nameof(MicDenoise));

        NotifyPropertyChanged(nameof(VOXEnabled));
        NotifyPropertyChanged(nameof(VOXMinimimumTXTime));
        NotifyPropertyChanged(nameof(VOXMode));
        NotifyPropertyChanged(nameof(VOXMinimumRMS));

        NotifyPropertyChanged(nameof(AllowTransmissionsRecording));
        NotifyPropertyChanged(nameof(RecordTransmissions));
        NotifyPropertyChanged(nameof(SingleFileMixdown));
        NotifyPropertyChanged(nameof(RecordingQuality));

        NotifyPropertyChanged(nameof(AutoSelectInputProfile));
        NotifyPropertyChanged(nameof(CheckForBetaUpdates));
        //SetSRSPathCommand
        NotifyPropertyChanged(nameof(RequireAdminToggle));
        NotifyPropertyChanged(nameof(VAICOMTXInhibitEnabled));
        NotifyPropertyChanged(nameof(ExpandInputDevices));
        NotifyPropertyChanged(nameof(AllowXInputController));
        NotifyPropertyChanged(nameof(PlayConnectionSounds));
        //TODO handle Profile list??

        NotifyPropertyChanged(nameof(DarkModeEnabled));

        NotifyPropertyChanged(nameof(RadioSwitchIsPTT));
        NotifyPropertyChanged(nameof(AutoSelectChannel));
        NotifyPropertyChanged(nameof(AlwaysAllowHotasControls));
        NotifyPropertyChanged(nameof(AlwaysAllowTransponderOverlayControls));
        NotifyPropertyChanged(nameof(AllowDCSPTT));
        NotifyPropertyChanged(nameof(AllowRotaryIncrement));
        NotifyPropertyChanged(nameof(PTTReleaseDelay));
        NotifyPropertyChanged(nameof(PTTStartDelay));
        NotifyPropertyChanged(nameof(RadioRxStart));
        NotifyPropertyChanged(nameof(RadioRxEnd));
        NotifyPropertyChanged(nameof(RadioTxStart));
        NotifyPropertyChanged(nameof(RadioTxEnd));
        NotifyPropertyChanged(nameof(SelectedRadioTransmissionStartEffect));
        NotifyPropertyChanged(nameof(SelectedRadioTransmissionEndEffect));
        NotifyPropertyChanged(nameof(SelectedIntercomStartTransmitEffect));
        NotifyPropertyChanged(nameof(SelectedIntercomEndTransmitEffect));
        NotifyPropertyChanged(nameof(RadioEncryptionEffectsToggle));
        NotifyPropertyChanged(nameof(RadioMIDSToggle));
        NotifyPropertyChanged(nameof(RadioSoundEffectsRatio));
        NotifyPropertyChanged(nameof(RadioSoundEffectsClipping));
        NotifyPropertyChanged(nameof(NATORadioToneToggle));
        NotifyPropertyChanged(nameof(NATORadioToneVolume));
        NotifyPropertyChanged(nameof(HQEffectToggle));
        NotifyPropertyChanged(nameof(HQEffectVolume));
        NotifyPropertyChanged(nameof(BackgroundRadioNoiseToggle));
        NotifyPropertyChanged(nameof(NoiseGainDB));
        NotifyPropertyChanged(nameof(HFNoiseGainDB));

        NotifyPropertyChanged(nameof(AmbientEffectToggle));
        NotifyPropertyChanged(nameof(AmbientEffectIntercomToggle));
        NotifyPropertyChanged(nameof(AmbientEffectVolume));

        NotifyPropertyChanged(nameof(RadioChannel1));
        NotifyPropertyChanged(nameof(RadioChannel2));
        NotifyPropertyChanged(nameof(RadioChannel3));
        NotifyPropertyChanged(nameof(RadioChannel4));
        NotifyPropertyChanged(nameof(RadioChannel5));
        NotifyPropertyChanged(nameof(RadioChannel6));
        NotifyPropertyChanged(nameof(RadioChannel7));
        NotifyPropertyChanged(nameof(RadioChannel8));
        NotifyPropertyChanged(nameof(RadioChannel9));
        NotifyPropertyChanged(nameof(RadioChannel10));
        NotifyPropertyChanged(nameof(Intercom));
        
        NotifyPropertyChanged(nameof(SelectedServerPresetConfiguration));
        NotifyPropertyChanged(nameof(ServerEAMRadioPresetEnabled));
        NotifyPropertyChanged(nameof(DisableExpansionRadios));
        NotifyPropertyChanged(nameof(InstructorModeEnabled));
        NotifyPropertyChanged(nameof(PerRadioModelEffects));

        //TODO send message to tell input to reload!
        //TODO pick up in inputhandler that settings have changed?
        EventBus.Instance.PublishOnUIThreadAsync(new ProfileChangedMessage());
    }
}
