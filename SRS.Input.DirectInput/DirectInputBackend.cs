using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;
using SharpDX.DirectInput;
using DeviceType = SharpDX.DirectInput.DeviceType;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Input;

/// <summary>Everything DirectInput finds that has buttons, and an Xbox controller if the player wants one.</summary>
/// <param name="window">DirectInput wants to know a window of the program. The keys also work without focus.</param>
/// <param name="folder">Can have a whitelist.txt and a blacklist.txt with product ids, one in each line.</param>
public sealed class DirectInputBackend(nint window, Func<ClientSettings> settings, string folder)
    : IInputBackend, IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly HashSet<Guid> _blacklist = Load(Path.Combine(folder, "blacklist.txt"),
    [
        new Guid("1b171b1c-0000-0000-0000-504944564944"),
        //Corsair K65 Gaming keyboard  It reports as a Joystick when its a keyboard...
        new Guid("1b091b1c-0000-0000-0000-504944564944"), // Corsair K70R Gaming Keyboard
        new Guid("1b1e1b1c-0000-0000-0000-504944564944"), //Corsair Gaming Scimitar RGB Mouse
        new Guid("16a40951-0000-0000-0000-504944564944"), //HyperX 7.1 Audio
        new Guid("b660044f-0000-0000-0000-504944564944"), // T500 RS Gear Shift
        new Guid("00f2068e-0000-0000-0000-504944564944") //CH PRO PEDALS USB
    ]);

    private readonly DirectInput _directInput = new();

    // devices that report incorrectly but should work
    private readonly HashSet<Guid> _whitelist = Load(Path.Combine(folder, "whitelist.txt"),
    [
        new Guid("1105231d-0000-0000-0000-504944564944"), //GTX Throttle
        new Guid("b351044f-0000-0000-0000-504944564944"), //F16 MFD 1 Usage: Generic Type: Supplemental
        new Guid("b352044f-0000-0000-0000-504944564944"), //F16 MFD 2 Usage: Generic Type: Supplemental
        new Guid("b353044f-0000-0000-0000-504944564944"), //F16 MFD 3 Usage: Generic Type: Supplemental
        new Guid("b354044f-0000-0000-0000-504944564944"), //F16 MFD 4 Usage: Generic Type: Supplemental
        new Guid("b355044f-0000-0000-0000-504944564944"), //F16 MFD 5 Usage: Generic Type: Supplemental
        new Guid("b356044f-0000-0000-0000-504944564944"), //F16 MFD 6 Usage: Generic Type: Supplemental
        new Guid("b357044f-0000-0000-0000-504944564944"), //F16 MFD 7 Usage: Generic Type: Supplemental
        new Guid("b358044f-0000-0000-0000-504944564944"), //F16 MFD 8 Usage: Generic Type: Supplemental
        new Guid("11401dd2-0000-0000-0000-504944564944"), //Leo Bodnar BUtton Box
        new Guid("204803eb-0000-0000-0000-504944564944"), // VPC Throttle
        new Guid("204303eb-0000-0000-0000-504944564944"), // VPC Stick
        new Guid("205403eb-0000-0000-0000-504944564944"), // VPC Throttle
        new Guid("205603eb-0000-0000-0000-504944564944"), // VPC Throttle
        new Guid("205503eb-0000-0000-0000-504944564944"), // VPC Throttle
        new Guid("82c43344-0000-0000-0000-504944564944"), //  LEFT VPC Rotor TCS
        new Guid("c2ab046d-0000-0000-0000-504944564944"), // Logitech G13 Joystick
        new Guid("aaaa3344-0000-0000-0000-504944564944") //K51, it uses VPC board
    ]);

    public void Dispose()
    {
        _directInput.Dispose();
    }

    public IReadOnlyList<IInputDevice> Open()
    {
        var current = settings();
        Logger.Info($"Starting Device Search. Expand Search: {current.ExpandControls}. " +
                    $"Use XInput (for Xbox controllers): {current.AllowXInputController}");

        var devices = new Dictionary<Guid, IInputDevice>();
        if (current.AllowXInputController)
        {
            var controller = new XboxController();
            devices.Add(controller.Id, controller);
        }

        foreach (var found in _directInput.GetDevices())
        {
            var name = $"{found.ProductGuid} {found.ProductName.Trim().Replace("\0", "")}";
            if (_blacklist.Contains(found.ProductGuid))
            {
                // pretends to be a joystick
                Logger.Info($"Found but ignoring blacklist device {name} Instance: {found.InstanceGuid} " +
                            $"Type: {found.Type}");
                continue;
            }

            Logger.Info($"Found Device ID:{name} Usage: {found.UsagePage} Type: {found.Type}");
            if (devices.ContainsKey(found.InstanceGuid)) continue;

            try
            {
                if (Open(found, current.ExpandControls) is not { } device) continue;
                devices.Add(found.InstanceGuid, device);
                Logger.Info($"Added Device ID:{name}");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Could not open {name}");
            }
        }

        return devices.Values.ToList();
    }

    private IInputDevice Open(DeviceInstance found, bool everything)
    {
        switch (found.Type)
        {
            case DeviceType.Keyboard:
                return new KeyboardDevice(Acquire(new Keyboard(_directInput)));
            case DeviceType.Mouse:
                return new MouseDevice(Acquire(new Mouse(_directInput)));
            case >= DeviceType.Joystick and <= DeviceType.FirstPerson:
                return new JoystickDevice(Acquire(new Joystick(_directInput, found.InstanceGuid)));
            default:
                return everything || _whitelist.Contains(found.ProductGuid)
                    ? new JoystickDevice(Acquire(new Joystick(_directInput, found.InstanceGuid)))
                    : null;
        }
    }

    private T Acquire<T>(T device) where T : Device
    {
        try
        {
            device.SetCooperativeLevel(window, CooperativeLevel.Background | CooperativeLevel.NonExclusive);
            device.Acquire();
            return device;
        }
        catch
        {
            device.Dispose();
            throw;
        }
    }

    private static HashSet<Guid> Load(string path, HashSet<Guid> known)
    {
        Logger.Info($"Attempt to load {path}");
        if (!File.Exists(path)) return known;

        foreach (var line in File.ReadAllLines(path))
            if (Guid.TryParse(line.Trim(), out var product))
            {
                known.Add(product);
                Logger.Info($"Added {product}");
            }

        return known;
    }
}