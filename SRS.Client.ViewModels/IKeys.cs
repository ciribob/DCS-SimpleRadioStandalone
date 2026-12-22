using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Something that can get a key. The words are up to the user interface.</summary>
public sealed record KeyAction(InputBinding Binding, string Name, string ModifierName)
{
    // the enum has them 100 apart
    public InputBinding Modifier => Binding + 100;
}

/// <summary>The keyboard, mouse and joysticks of this computer.</summary>
public interface IKeys
{
    /// <summary>In the order of the page.</summary>
    IReadOnlyList<KeyAction> Actions { get; }

    /// <summary>What is written on the key or button.</summary>
    string NameOf(InputDevice bound);

    /// <summary>Waits until something is pressed. Without <see cref="InputDevice.InputBind" />.</summary>
    Task<InputDevice> WaitForPressAsync(CancellationToken cancellationToken);

    /// <summary>Looks for devices again.</summary>
    void Rescan();
}