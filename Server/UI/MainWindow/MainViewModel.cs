using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Server.UI.ClientAdmin;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.UI.MainWindow;

public sealed class MainViewModel : Screen, IHandle<ServerStateMessage>
{
    private readonly ClientAdminViewModel _clientAdminViewModel;
    private readonly IEventAggregator _eventAggregator;
    private readonly IWindowManager _windowManager;
    private readonly ServerSettingsStore _settings;
    private readonly Logger Logger = LogManager.GetCurrentClassLogger();
    
        private DispatcherTimer _passwordDebounceTimer = null;

    public MainViewModel(IWindowManager windowManager, IEventAggregator eventAggregator,
        ClientAdminViewModel clientAdminViewModel, ServerSettingsStore settings)
    {
        _settings = settings;
        IsExternalAWACSModeEnabled = settings.Current.ExternalAwacsMode;
        _externalAWACSModeBluePassword = settings.Current.ExternalAwacsBluePassword;
        _externalAWACSModeRedPassword = settings.Current.ExternalAwacsRedPassword;
        _testFrequencies = settings.Current.TestFrequencies;
        _globalLobbyFrequencies = settings.Current.GlobalLobbyFrequencies;

            //Thread.CurrentThread.CurrentUICulture = new CultureInfo("zh-CN");
        _windowManager = windowManager;
        _eventAggregator = eventAggregator;
        _clientAdminViewModel = clientAdminViewModel;
        _eventAggregator.SubscribeOnUIThread(this);

        DisplayName = $"{Properties.Resources.TitleServer} - {UpdaterChecker.VERSION} - {ListeningPort}" ;

        Logger.Info("DCS-SRS Server Running - " + UpdaterChecker.VERSION);
    }

    public bool IsServerRunning { get; private set; } = true;

        public string ServerButtonText => IsServerRunning ? $"{Properties.Resources.BtnStopServer}" : $"{Properties.Resources.BtnStartServer}";

        public int NodeLimit
        {
            get => _settings.Current.RetransmissionNodeLimit;
            set
            {
                _settings.Update(s => s with { RetransmissionNodeLimit = value });
            }
        }

    public int ClientsCount { get; private set; }

        public string RadioSecurityText
            =>
                _settings.Current.CoalitionAudioSecurity
                    ? $"{Properties.Resources.BtnOn}"
                    : $"{Properties.Resources.BtnOff}";

        public string SpectatorAudioText
            =>
                _settings.Current.SpectatorsAudioDisabled
                    ? $"{Properties.Resources.BtnDisabled}"
                    : $"{Properties.Resources.BtnEnabled}";

        public string ExportListText
            =>
                _settings.Current.ClientExportEnabled
                    ? $"{Properties.Resources.BtnOn}"
                    : $"{Properties.Resources.BtnOff}";

        public string LOSText
            => _settings.Current.LineOfSightEnabled ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string DistanceLimitText
            => _settings.Current.DistanceLimitEnabled ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

    public string RealRadioText
            => _settings.Current.RealisticRadioTx ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string IRLRadioRxText
            => _settings.Current.RealisticRadioRxInterference ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string RadioExpansion
            => _settings.Current.RadioExpansion ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string CheckForBetaUpdates
            => _settings.Current.CheckForBetaUpdates ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string ExternalAWACSMode
            => _settings.Current.ExternalAwacsMode ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string AllowRadioEncryption
            => _settings.Current.RadioEncryptionAllowed ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string StrictRadioEncryption
            => _settings.Current.StrictRadioEncryption ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public bool IsExternalAWACSModeEnabled { get; set; }

        private string _externalAWACSModeBluePassword;
        public string ExternalAWACSModeBluePassword
        {
            get { return _externalAWACSModeBluePassword; }
            set
            {
                _externalAWACSModeBluePassword = value.Trim();
                if (_passwordDebounceTimer != null)
                {
                    _passwordDebounceTimer.Stop();
                    _passwordDebounceTimer.Tick -= PasswordDebounceTimerTick;
                    _passwordDebounceTimer = null;
                }

                _passwordDebounceTimer = new DispatcherTimer();
                _passwordDebounceTimer.Tick += PasswordDebounceTimerTick;
                _passwordDebounceTimer.Interval = TimeSpan.FromMilliseconds(500);
                _passwordDebounceTimer.Start();

                NotifyOfPropertyChange(() => ExternalAWACSModeBluePassword);
            }
        }

        private string _externalAWACSModeRedPassword;
        public string ExternalAWACSModeRedPassword
        {
            get { return _externalAWACSModeRedPassword; }
            set
            {
                _externalAWACSModeRedPassword = value.Trim();
                if (_passwordDebounceTimer != null)
                {
                    _passwordDebounceTimer.Stop();
                    _passwordDebounceTimer.Tick -= PasswordDebounceTimerTick;
                    _passwordDebounceTimer = null;
                }

                _passwordDebounceTimer = new DispatcherTimer();
                _passwordDebounceTimer.Tick += PasswordDebounceTimerTick;
                _passwordDebounceTimer.Interval = TimeSpan.FromMilliseconds(500);
                _passwordDebounceTimer.Start();

                NotifyOfPropertyChange(() => ExternalAWACSModeRedPassword);
            }
        }

        private string _testFrequencies;

        private DispatcherTimer _testFrequenciesDebounceTimer;

    public string TestFrequencies
    {
            get { return _testFrequencies; }
        set
        {
            _testFrequencies = value.Trim();
            if (_testFrequenciesDebounceTimer != null)
            {
                _testFrequenciesDebounceTimer.Stop();
                _testFrequenciesDebounceTimer.Tick -= TestFrequenciesDebounceTimerTick;
                _testFrequenciesDebounceTimer = null;
            }

            _testFrequenciesDebounceTimer = new DispatcherTimer();
            _testFrequenciesDebounceTimer.Tick += TestFrequenciesDebounceTimerTick;
            _testFrequenciesDebounceTimer.Interval = TimeSpan.FromMilliseconds(500);
            _testFrequenciesDebounceTimer.Start();

            NotifyOfPropertyChange(() => TestFrequencies);
        }
    }

        private string _globalLobbyFrequencies;

        private DispatcherTimer _globalLobbyFrequenciesDebounceTimer;

        public string GlobalLobbyFrequencies
        {
            get { return _globalLobbyFrequencies; }
            set
            {
                _globalLobbyFrequencies = value.Trim();
                if (_globalLobbyFrequenciesDebounceTimer != null)
                {
                    _globalLobbyFrequenciesDebounceTimer.Stop();
                    _globalLobbyFrequenciesDebounceTimer.Tick -= GlobalLobbyFrequenciesDebounceTimerTick;
                    _globalLobbyFrequenciesDebounceTimer = null;
                }

                _globalLobbyFrequenciesDebounceTimer = new DispatcherTimer();
                _globalLobbyFrequenciesDebounceTimer.Tick += GlobalLobbyFrequenciesDebounceTimerTick;
                _globalLobbyFrequenciesDebounceTimer.Interval = TimeSpan.FromMilliseconds(500);
                _globalLobbyFrequenciesDebounceTimer.Start();

                NotifyOfPropertyChange(() => GlobalLobbyFrequencies);
            }
        }

        public string OverrideEffectsOnGlobal 
            => _settings.Current.RadioEffectOverride ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string TunedCountText
            => _settings.Current.ShowTunedCount ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string LotATCExportText
            => _settings.Current.LotATCExportEnabled ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string ShowTransmitterNameText
            => _settings.Current.ShowTransmitterName ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string TransmissionLogEnabledText
            => _settings.Current.TransmissionLogEnabled ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";

        public string ServerPresetsEnabledText
            => _settings.Current.PresetsEnabled ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";
        
        public string ServerEAMRadioPresetEnabledText
            => _settings.Current.ExternalAwacsRadioPresetEnabled ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";
        
        public int ListeningPort
            => _settings.Current.Port;
        
        public string AllowInstructorMode
            => _settings.Current.InstructorModeAllowed ? $"{Properties.Resources.BtnOn}" : $"{Properties.Resources.BtnOff}";


    public Task HandleAsync(ServerStateMessage message, CancellationToken token)
    {
        IsServerRunning = message.IsRunning;
        ClientsCount = message.Count;
            return Task.CompletedTask;
    }

    public void ServerStartStop()
    {
        if (IsServerRunning)
            _eventAggregator.PublishOnBackgroundThreadAsync(new StopServerMessage());
        else
            _eventAggregator.PublishOnBackgroundThreadAsync(new StartServerMessage());
    }

    public void ShowClientList()
    {
        IDictionary<string, object> settings = new Dictionary<string, object>
        {
            { "Icon", new BitmapImage(new Uri("pack://application:,,,/SRS-Server;component/server-10.ico")) },
            { "ResizeMode", ResizeMode.CanMinimize }
        };
        _windowManager.ShowWindowAsync(_clientAdminViewModel, null, settings);
    }

        public void RadioSecurityToggle()
        {
            var newSetting = RadioSecurityText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { CoalitionAudioSecurity = newSetting });
            NotifyOfPropertyChange(() => RadioSecurityText);

        }

        public void SpectatorAudioToggle()
        {
            var newSetting = SpectatorAudioText != $"{Properties.Resources.BtnDisabled}";
            _settings.Update(s => s with { SpectatorsAudioDisabled = newSetting });
            NotifyOfPropertyChange(() => SpectatorAudioText);

        }

        public void ExportListToggle()
        {
            var newSetting = ExportListText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { ClientExportEnabled = newSetting });
            NotifyOfPropertyChange(() => ExportListText);

        }

        public void LOSToggle()
        {
            var newSetting = LOSText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { LineOfSightEnabled = newSetting });
            NotifyOfPropertyChange(() => LOSText);

        }

        public void DistanceLimitToggle()
        {
            var newSetting = DistanceLimitText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { DistanceLimitEnabled = newSetting });
            NotifyOfPropertyChange(() => DistanceLimitText);

        }

    public void RealRadioToggle()
    {
            var newSetting = RealRadioText != $"{Properties.Resources.BtnOn}";
        _settings.Update(s => s with { RealisticRadioTx = newSetting });
        NotifyOfPropertyChange(() => RealRadioText);

    }

        public void IRLRadioRxBehaviourToggle()
        {
            var newSetting = IRLRadioRxText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { RealisticRadioRxInterference = newSetting });
            NotifyOfPropertyChange(() => IRLRadioRxText);

        }

        public void RadioExpansionToggle()
        {
            var newSetting = RadioExpansion != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { RadioExpansion = newSetting });
            NotifyOfPropertyChange(() => RadioExpansion);

        }

        public void AllowRadioEncryptionToggle()
        {
            var newSetting = AllowRadioEncryption != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { RadioEncryptionAllowed = newSetting });
            NotifyOfPropertyChange(() => AllowRadioEncryption);

        }

        public void StrictRadioEncryptionToggle()
        {
            var newSetting = StrictRadioEncryption != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { StrictRadioEncryption = newSetting });
            NotifyOfPropertyChange(() => StrictRadioEncryption);

        }

        public void CheckForBetaUpdatesToggle()
        {
            var newSetting = CheckForBetaUpdates != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { CheckForBetaUpdates = newSetting });
            NotifyOfPropertyChange(() => CheckForBetaUpdates);

        }

        public void OverrideEffectsOnGlobalToggle()
        {
            var newSetting = OverrideEffectsOnGlobal != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { RadioEffectOverride = newSetting });
            NotifyOfPropertyChange(() => OverrideEffectsOnGlobal);

        }

        public void ExternalAWACSModeToggle()
        {
            var newSetting = ExternalAWACSMode != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { ExternalAwacsMode = newSetting });

            IsExternalAWACSModeEnabled = newSetting;

            NotifyOfPropertyChange(() => ExternalAWACSMode);
            NotifyOfPropertyChange(() => IsExternalAWACSModeEnabled);

        }

        private void PasswordDebounceTimerTick(object sender, EventArgs e)
        {
            _settings.Update(s => s with
            {
                ExternalAwacsBluePassword = _externalAWACSModeBluePassword,
                ExternalAwacsRedPassword = _externalAWACSModeRedPassword
            });

            _passwordDebounceTimer.Stop();
            _passwordDebounceTimer.Tick -= PasswordDebounceTimerTick;
            _passwordDebounceTimer = null;
        }


    private void TestFrequenciesDebounceTimerTick(object sender, EventArgs e)
    {
        _settings.Update(s => s with { TestFrequencies = _testFrequencies });

        _testFrequenciesDebounceTimer.Stop();
        _testFrequenciesDebounceTimer.Tick -= TestFrequenciesDebounceTimerTick;
        _testFrequenciesDebounceTimer = null;
    }

        private void GlobalLobbyFrequenciesDebounceTimerTick(object sender, EventArgs e)
        {
            _settings.Update(s => s with { GlobalLobbyFrequencies = _globalLobbyFrequencies });

            _globalLobbyFrequenciesDebounceTimer.Stop();
            _globalLobbyFrequenciesDebounceTimer.Tick -= GlobalLobbyFrequenciesDebounceTimerTick;
            _globalLobbyFrequenciesDebounceTimer = null;
        }

        public void TunedCountToggle()
        {
            var newSetting = TunedCountText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { ShowTunedCount = newSetting });
            NotifyOfPropertyChange(() => TunedCountText);

        }
        
        public void AllowInstructorModeToggle()
        {
            var newSetting = AllowInstructorMode != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { InstructorModeAllowed = newSetting });
            NotifyOfPropertyChange(() => AllowInstructorMode);

        }

        public void LotATCExportToggle()
        {
            var newSetting = LotATCExportText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { LotATCExportEnabled = newSetting });
            NotifyOfPropertyChange(() => LotATCExportText);

        }

        public void ShowTransmitterNameToggle()
        {
            var newSetting = ShowTransmitterNameText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { ShowTransmitterName = newSetting });
            NotifyOfPropertyChange(() => ShowTransmitterNameText);

        }

        public void TransmissionLogEnabledToggle()
        {
            var newSetting = TransmissionLogEnabledText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { TransmissionLogEnabled = newSetting });
            NotifyOfPropertyChange(() => TransmissionLogEnabledText);

        }

        public int ArchiveLimit
        {
            get => _settings.Current.TransmissionLogRetention;
            set
            {
                _settings.Update(s => s with { TransmissionLogRetention = value });

            }
        }
        
        public void ServerPresetsEnabledToggle()
        {
            var newSetting = ServerPresetsEnabledText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { PresetsEnabled = newSetting });
            NotifyOfPropertyChange(() => ServerPresetsEnabledText);

        }
        
        public void ServerEAMRadioPresetEnabledToggle()
        {
            var newSetting = ServerEAMRadioPresetEnabledText != $"{Properties.Resources.BtnOn}";
            _settings.Update(s => s with { ExternalAwacsRadioPresetEnabled = newSetting });
            NotifyOfPropertyChange(() => ServerEAMRadioPresetEnabledText);

        }
}