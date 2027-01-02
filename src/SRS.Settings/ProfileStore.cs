using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using NLog;
using SRS.Settings.Files;
using SRS.Settings.Input;

namespace SRS.Settings;

/// <summary>
///     The client's profiles, one file each. As a settings store it's always the selected profile, so selecting
///     another one raises Changed too.
/// </summary>
public sealed class ProfileStore : ISettingsStore<ProfileSettings>, IDisposable
{
    public const string DefaultName = "default";

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        DefaultName, "global", "global_profile", "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private readonly string? _folder; // null if nothing is saved
    private readonly ISettingsStore<ClientSettings> _settings;
    private volatile ImmutableList<Profile> _profiles;
    private volatile Profile _selected;

    /// <param name="folder">Null to keep them in memory only.</param>
    public ProfileStore(string? folder, ISettingsStore<ClientSettings> settings)
    {
        _folder = folder;
        _settings = settings;
        _profiles = CleanList(settings.Current.ProfileNames).Select(name => Open(name)).ToImmutableList();
        _selected = Default;
        SaveList();
    }

    public IReadOnlyList<string> Names => _profiles.Select(p => p.Name).ToList();
    public string SelectedName => _selected.Name;

    /// <summary>The selected profile's keys and buttons. Never changes; a new one replaces it.</summary>
    public IReadOnlyDictionary<InputBinding, InputDevice> Bindings => _selected.Bindings;

    private Profile Default => Find(DefaultName)!;

    public void Dispose()
    {
        foreach (var profile in _profiles) profile.Dispose();
    }

    public ProfileSettings Current => _selected.Current;

    public event Action<ProfileSettings, ProfileSettings>? Changed;

    /// <summary>Another profile was selected, with other settings and keys. Raised after Changed, on the same thread.</summary>
    public event Action? Selected;

    public void Update(Func<ProfileSettings, ProfileSettings> change)
    {
        _selected.Update(change);
    }

    public bool Exists(string name)
    {
        return Find(name) != null;
    }

    public void Select(string name)
    {
        Select(Find(name) ?? Default);
    }

    /// <summary>
    ///     The profile for an aircraft: one for the seat, such as "UH-1H_2" for the copilot, then one with exactly its
    ///     name, then one its name starts with. Only letters and digits count for that. Otherwise the default one.
    /// </summary>
    /// <param name="aircraft">What the game calls it, such as "F-16C_50".</param>
    /// <param name="seat">0 for the first.</param>
    public string NameFor(string aircraft, int seat)
    {
        var names = Names;
        aircraft = (aircraft ?? "").Trim();
        var cleaned = LettersAndDigits(aircraft);
        return names.FirstOrDefault(name =>
                   name.Trim().EndsWith($"_{seat + 1}", StringComparison.Ordinal) && StartsWith(name.Split('_')[0]))
               ?? names.FirstOrDefault(name => name.Trim().Equals(aircraft, StringComparison.OrdinalIgnoreCase))
               ?? names.FirstOrDefault(name => !name.Contains('_') && StartsWith(name))
               ?? DefaultName;

        bool StartsWith(string name)
        {
            var start = LettersAndDigits(name);
            return start != "" && cleaned.StartsWith(start, StringComparison.OrdinalIgnoreCase);
        }
    }

    public void SetBinding(InputDevice device)
    {
        _selected.SetBinding(device);
    }

    public void RemoveBinding(InputBinding binding)
    {
        _selected.RemoveBinding(binding);
    }

    /// <summary>
    ///     Adds an empty profile, or if there's already a file for one of that name, such as one copied there from
    ///     another PC, that.
    /// </summary>
    /// <returns>False if that file can't be read. Nothing has changed then.</returns>
    public bool Add(string name)
    {
        if (!CanUse(name)) return true;

        try
        {
            _profiles = _profiles.Add(Open(name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Logger.Error(e, $"Unable to open profile {name}");
            return false;
        }

        SaveList();
        return true;
    }

    /// <returns>False if the file could not be copied. Nothing has changed then.</returns>
    public bool Copy(string from, string to)
    {
        var source = Find(from);
        if (source == null || !CanUse(to)) return true;

        source.Flush();
        try
        {
            if (_folder != null) File.Copy(FileName(from), FileName(to), true);
            _profiles = _profiles.Add(Open(to, source.Text));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Logger.Error(e, $"Unable to copy profile {from} to {to}");
            return false;
        }

        SaveList();
        Select(Default);
        return true;
    }

    public void Rename(string from, string to)
    {
        var profile = Find(from);
        if (profile == null || profile == Default || from == to) return;

        // changing only the case is fine: it's the same file on Windows
        if (!from.Equals(to, StringComparison.OrdinalIgnoreCase) && !CanUse(to)) return;

        var place = _profiles.IndexOf(profile);
        var text = profile.Text;
        Close(profile);
        try
        {
            if (_folder != null) File.Move(FileName(from), FileName(to), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Logger.Error(e, $"Unable to rename profile {from} to {to}");
            to = from;
        }

        _profiles = _profiles.Insert(place, Open(to, text));
        SaveList();
    }

    public void Remove(string name)
    {
        var profile = Find(name);
        if (profile == null || profile == Default) return;

        Close(profile);
        SaveList();
        try
        {
            if (_folder != null) File.Delete(FileName(name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Logger.Error(e, $"Unable to delete profile {name}");
        }
    }

    // A game can select a profile at any time, on its own thread, and one that is closed doesn't save any more
    private void Close(Profile profile)
    {
        _profiles = _profiles.Remove(profile);
        Select(Default);
        profile.Dispose();
        if (_selected == profile) Select(Default);
    }

    /// <summary>
    ///     Makes what the user typed usable as a profile name, and so as a file name. Empty if nothing is left of it.
    /// </summary>
    public static string CleanName(string name)
    {
        var cleaned = new string((name ?? "").Where(c => !char.IsControl(c) && !"<>:\"/\\|?*".Contains(c)).ToArray())
            .Replace(".cfg", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

        // default always exists, global.cfg is the client's own settings, and Windows reserves the others
        return ReservedNames.Contains(cleaned) ? cleaned + " 1" : cleaned;
    }

    private bool CanUse(string name)
    {
        if (!Exists(name)) return true;
        Logger.Warn($"There already is a profile {name}");
        return false;
    }

    private void Select(Profile profile)
    {
        var old = _selected;
        _selected = profile;
        if (old == profile) return;

        Changed?.Invoke(old.Current, profile.Current);
        Selected?.Invoke();
    }

    private Profile? Find(string name)
    {
        return _profiles.Find(p => p.Name.Equals(WithoutExtension(name), StringComparison.OrdinalIgnoreCase));
    }

    /// <param name="text">What is in it, if it isn't in a file.</param>
    private Profile Open(string name, string text = "")
    {
        const string section = "Client Settings";
        var profile = new Profile(name, _folder == null
            ? SettingsFile.InMemory(section, "Version", text)
            : new SettingsFile(FileName(name), section, "Version"));
        profile.Changed += (old, now) =>
        {
            if (profile == _selected) Changed?.Invoke(old, now);
        };
        return profile;
    }

    private void SaveList()
    {
        var names = Names;
        if (!names.SequenceEqual(_settings.Current.ProfileNames))
            _settings.Update(s => s with { ProfileNames = names });
    }

    private string FileName(string profile)
    {
        // global.cfg, in the same folder, holds the client's own settings
        if (profile.Equals("global", StringComparison.OrdinalIgnoreCase)) profile = "global_profile";
        return Path.Combine(_folder ?? "", profile + ".cfg");
    }

    private static string LettersAndDigits(string text)
    {
        return string.Concat(text.Where(char.IsAsciiLetterOrDigit));
    }

    private static string WithoutExtension(string name)
    {
        return name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    private static List<string> CleanList(IReadOnlyList<string> saved)
    {
        // "Hornet.cfg" and "Hornet" are the same profile, and so are names that differ only in case
        var all = saved.Select(WithoutExtension).ToList();
        var names = all.Where(name => !string.IsNullOrWhiteSpace(name) && !IsDefault(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // there is always a default profile, wherever the file lists it
        names.Insert(Math.Clamp(all.FindIndex(IsDefault), 0, names.Count), DefaultName);
        return names;

        static bool IsDefault(string name)
        {
            return name.Equals(DefaultName, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class Profile : FileSettingsStore<ProfileSettings>, IDisposable
    {
        private volatile IReadOnlyDictionary<InputBinding, InputDevice> _bindings;

        public Profile(string name, SettingsFile file) : base(Prepare(file), ProfileSettings.Map, new ProfileSettings())
        {
            Name = name;
            _bindings = File.Read(f => Enum.GetValues<InputBinding>().Select(b => ReadBinding(f, b))
                .OfType<InputDevice>().ToDictionary(d => d.InputBind));
            Flush();
        }

        private static SettingsFile Prepare(SettingsFile file)
        {
            file.Change(ProfileSettings.TakeOverAmbientVolume);
            return file;
        }

        public string Name { get; }
        public string Text => File.Text;
        public IReadOnlyDictionary<InputBinding, InputDevice> Bindings => _bindings;

        public void Dispose()
        {
            File.Dispose();
        }

        public void SetBinding(InputDevice device)
        {
            device.DeviceName = device.DeviceName.Replace("\0", "");
            var section = device.InputBind.ToString();
            File.Change(f =>
            {
                f.RemoveSection(section);
                f.Set(section, "name", device.DeviceName);
                f.Set(section, "button", device.Button.ToString(CultureInfo.InvariantCulture));
                f.Set(section, "value", device.ButtonValue.ToString(CultureInfo.InvariantCulture));
                f.Set(section, "guid", device.InstanceGuid.ToString());
                _bindings = new Dictionary<InputBinding, InputDevice>(_bindings) { [device.InputBind] = device };
            });
        }

        public void RemoveBinding(InputBinding binding)
        {
            File.Change(f =>
            {
                f.RemoveSection(binding.ToString());
                var bindings = new Dictionary<InputBinding, InputDevice>(_bindings);
                bindings.Remove(binding);
                _bindings = bindings;
            });
        }

        private static InputDevice? ReadBinding(ConfigFile file, InputBinding binding)
        {
            var section = binding.ToString();
            if (!file.HasSection(section)) return null;

            if (Number("button", out var button) && Number("value", out var value) &&
                Guid.TryParse(file.Get(section, "guid"), out var guid))
                return new InputDevice
                {
                    InputBind = binding, DeviceName = file.Get(section, "name") ?? "", Button = button,
                    ButtonValue = value, InstanceGuid = guid
                };

            Logger.Error($"Can't read the binding for {section}");
            return null;

            bool Number(string key, out int number)
            {
                return int.TryParse(file.Get(section, key), NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out number);
            }
        }
    }
}