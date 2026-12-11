using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;

public static class RecordingConsentHelper
{
    public static bool ToggleAllowRecording()
    {
        var current = GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.AllowRecording);
        var updated = !current;
        SetAllowRecording(updated);
        return updated;
    }

    public static void SetAllowRecording(bool allowRecording)
    {
        var settings = GlobalSettingsStore.Instance;
        settings.SetClientSetting(GlobalSettingsKeys.AllowRecording, allowRecording);

        var clientState = ClientStateSingleton.Instance;
        if (clientState.IsConnected)
        {
            EventBus.Instance.PublishOnBackgroundThreadAsync(new UnitUpdateMessage
            {
                FullUpdate = false,
                UnitUpdate = new SRClientBase
                {
                    ClientGuid = clientState.ShortGUID,
                    Coalition = clientState.PlayerCoaltionLocationMetadata.side,
                    LatLngPosition = clientState.PlayerCoaltionLocationMetadata.LngLngPosition,
                    Seat = clientState.PlayerCoaltionLocationMetadata.seat,
                    Name = clientState.LastSeenName,
                    AllowRecord = allowRecording,
                    DISEntityId = settings.GetClientSettingInt(GlobalSettingsKeys.DISEntityID)
                }
            });
        }

        EventBus.Instance.PublishOnUIThreadAsync(new AllowRecordingChangedMessage(allowRecording));
    }
}
