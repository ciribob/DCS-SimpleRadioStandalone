using SRS.Client.ViewModels;
using SRS.Texts;

namespace SRS.Client.Desktop;

public static class TranslatedWords
{
    public static ClientWords Get()
    {
        return new ClientWords
        {
            NoRadio = ClientTexts.OverlayNoRadio, Unknown = ClientTexts.ValueUnknown, Intercom = ClientTexts.OverlayIntercom,
            NoIntercom = ClientTexts.OverlayNoIntercom, DataLink = ClientTexts.OverlayMIDS, Off = ClientTexts.ValueOFF,
            HotasControls = ClientTexts.OverlayHotasControls, CockpitControls = ClientTexts.OverlayCockpitControls,
            SimultaneousOn = ClientTexts.OverlaySimulTransON, SimultaneousOff = ClientTexts.OverlaySimulTransOFF,
            AvailableInCockpit = ClientTexts.OverlayAvailableCockpit, DisabledInSRS = ClientTexts.OverlayDisabledSRS,
            OverlayOnly = ClientTexts.OverlayNotAvailable, NotAvailable = ClientTexts.ValueNotAvailable,
            NoAircraft = ClientTexts.MsgNoAircraft, NoCrew = ClientTexts.MsgNoCrew,
            PresetFileCreated = ClientTexts.MsgPresetFileCreated, OpenPresetFile = ClientTexts.MsgOpenPresetFile,

            Error = ClientTexts.MsgBoxError, PasswordRefused = ClientTexts.MsgPasswordRefused,
            ProfileNotOpened = ClientTexts.MsgProfileNotOpened,
            ProfileNotCopied = ClientTexts.MsgProfileNotCopied, DefaultProfileNotRenamed = ClientTexts.MsgBoxErrorRenameText,
            DefaultProfileNotDeleted = ClientTexts.MsgBoxErrorInputText, Favourites = ClientTexts.MsgFavourites,
            FavouritesNotLoaded = ClientTexts.MsgFavouritesNotLoaded,
            FavouritesNotSavedTitle = ClientTexts.MsgFavouritesNotSavedTitle,
            FavouritesNotSaved = ClientTexts.MsgFavouritesNotSaved,

            SavedDeviceMissing = ClientTexts.MsgSavedDeviceMissing, InputError = ClientTexts.MsgInputError,
            InputProblem = ClientTexts.MsgInputProblem, OutputError = ClientTexts.MsgBoxAudioError,
            OutputProblem = ClientTexts.MsgOutputProblem, OwnVoiceProblem = ClientTexts.MsgOwnVoiceProblem,
            AudioError = ClientTexts.MsgAudioError, AudioProblem = ClientTexts.MsgAudioProblem,
            Microphone = ClientTexts.MicLabel, Speakers = ClientTexts.MsgSpeakers, MicOutput = ClientTexts.MsgMicOutput,
            HasDisconnected = ClientTexts.MsgHasDisconnected, ChooseAnotherDevice = ClientTexts.MsgChooseAnotherDevice,
            ChooseAnotherDeviceAndConnect = ClientTexts.MsgChooseAnotherDeviceAndConnect,
            PostYourLog = ClientTexts.MsgPostYourLog, DeviceNotAllowed = ClientTexts.MsgDeviceNotAllowed,
            DeviceGone = ClientTexts.MsgDeviceGone, DeviceFormat = ClientTexts.MsgDeviceFormat,
            DeviceInUse = ClientTexts.MsgDeviceInUse, NoAudioService = ClientTexts.MsgNoAudioService
        };
    }
}