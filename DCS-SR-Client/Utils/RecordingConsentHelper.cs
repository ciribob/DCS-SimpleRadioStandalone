using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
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
        GlobalSettingsStore.Instance.SetClientSetting(GlobalSettingsKeys.AllowRecording, allowRecording);

        if (ClientStateSingleton.Instance.IsConnected)
        {
            EventBus.Instance.PublishOnBackgroundThreadAsync(new RecordingConsentUpdateMessage
            {
                AllowRecord = allowRecording
            });
        }

        EventBus.Instance.PublishOnUIThreadAsync(new AllowRecordingChangedMessage(allowRecording));
    }
}
