using System.Collections.Generic;
using SRS.Client.ViewModels;
using SRS.Settings.Input;
using SRS.Texts;

namespace SRS.Client.WPF.UI;

/// <summary>Everything that can get a key, in the order of the controls page.</summary>
internal static class TranslatedKeys
{
    public static IReadOnlyList<KeyAction> Get()
    {
        return
        [
            Action(InputBinding.Switch1, ClientTexts.InputRadio1),
            Action(InputBinding.Switch2, ClientTexts.InputRadio2),
            Action(InputBinding.Switch3, ClientTexts.InputRadio3),
            Action(InputBinding.Ptt, ClientTexts.InputPTT),
            Action(InputBinding.Intercom, ClientTexts.InputIntercom),
            Action(InputBinding.IntercomPTT, ClientTexts.InputIntercomPTT),
            Action(InputBinding.OverlayToggle, ClientTexts.InputRadioOverlay),
            Action(InputBinding.Switch4, ClientTexts.InputRadio4),
            Action(InputBinding.Switch5, ClientTexts.InputRadio5),
            Action(InputBinding.Switch6, ClientTexts.InputRadio6),
            Action(InputBinding.Switch7, ClientTexts.InputRadio7),
            Action(InputBinding.Switch8, ClientTexts.InputRadio8),
            Action(InputBinding.Switch9, ClientTexts.InputRadio9),
            Action(InputBinding.Switch10, ClientTexts.InputRadio10),
            Action(InputBinding.Up100, ClientTexts.InputUp100),
            Action(InputBinding.Up10, ClientTexts.InputUp10),
            Action(InputBinding.Up1, ClientTexts.InputUp1),
            Action(InputBinding.Up01, ClientTexts.InputUp01),
            Action(InputBinding.Up001, ClientTexts.InputUp001),
            Action(InputBinding.Up0001, ClientTexts.InputUp0001),
            Action(InputBinding.Down100, ClientTexts.InputDown100),
            Action(InputBinding.Down10, ClientTexts.InputDown10),
            Action(InputBinding.Down1, ClientTexts.InputDown1),
            Action(InputBinding.Down01, ClientTexts.InputDown01),
            Action(InputBinding.Down001, ClientTexts.InputDown001),
            Action(InputBinding.Down0001, ClientTexts.InputDown0001),
            Action(InputBinding.ToggleGuard, ClientTexts.InputToggleGuard),
            Action(InputBinding.NextRadio, ClientTexts.InputNextRadio),
            Action(InputBinding.PreviousRadio, ClientTexts.InputPreviousRadio),
            Action(InputBinding.ToggleEncryption, ClientTexts.InputToggleEncryption),
            Action(InputBinding.EncryptionKeyIncrease, ClientTexts.InputEncryptionIncrease),
            Action(InputBinding.EncryptionKeyDecrease, ClientTexts.InputEncryptionDecrease),
            Action(InputBinding.RadioChannelUp, ClientTexts.InputRadioChannelUp),
            Action(InputBinding.RadioChannelDown, ClientTexts.InputRadioChannelDown),
            Action(InputBinding.TransponderIDENT, ClientTexts.InputTransponderIDENT),
            Action(InputBinding.TransponderPowerToggle, ClientTexts.InputTransponderPower),
            Action(InputBinding.RadioVolumeUp, ClientTexts.InputRadioVolumeUp),
            Action(InputBinding.RadioVolumeDown, ClientTexts.InputRadioVolumeDown),
            Action(InputBinding.AwacsOverlayToggle, ClientTexts.InputAwacsOverlay)
        ];
    }

    private static KeyAction Action(InputBinding binding, string name)
    {
        return new KeyAction(binding, name, $"{name} {ClientTexts.InputModifier}");
    }
}
