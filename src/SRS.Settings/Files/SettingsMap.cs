using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SRS.Settings.Files;

/// <summary>
///     Which section and key of a .cfg file each property of a settings record is stored under, and how. Written out
///     by hand rather than found by reflection, so it works in NativeAOT builds and renaming a property can't
///     change a file.
/// </summary>
public sealed class SettingsMap<T> where T : class
{
    private readonly List<Entry> _entries = new();

    public IEnumerable<string> Keys => _entries.Select(e => e.Key);

    /// <summary>All of a record that this one is based on.</summary>
    /// <typeparam name="TBase">Its values have to be set with <c>with</c>, which keeps the type.</typeparam>
    public void Include<TBase>(SettingsMap<TBase> map) where TBase : class
    {
        _entries.AddRange(map._entries.Select(entry => new BaseEntry<TBase>(entry)
            { Section = entry.Section, Key = entry.Key }));
    }

    public void Bool(string section, string key, Func<T, bool> get, Func<T, bool, T> set)
    {
        Add(section, key, get, set, v => v ? "true" : "false", ParseBool);
    }

    public void Int(string section, string key, Func<T, int> get, Func<T, int, T> set, int min = int.MinValue,
        int max = int.MaxValue)
    {
        Add(section, key, get, set, v => v.ToString(CultureInfo.InvariantCulture),
            t => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= min && v <= max
                ? (true, v)
                : default);
    }

    public void Double(string section, string key, Func<T, double> get, Func<T, double, T> set)
    {
        Add(section, key, get, set, v => v.ToString(CultureInfo.InvariantCulture),
            t => double.TryParse(t, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture,
                out var v) && double.IsFinite(v)
                ? (true, v)
                : default);
    }

    public void Float(string section, string key, Func<T, float> get, Func<T, float, T> set)
    {
        Add(section, key, get, set, v => v.ToString(CultureInfo.InvariantCulture),
            t => float.TryParse(t, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture,
                out var v) && float.IsFinite(v)
                ? (true, v)
                : default);
    }

    public void Text(string section, string key, Func<T, string> get, Func<T, string, T> set)
    {
        Add(section, key, get, set, v => v ?? "", t => (true, t));
    }

    public void Choice<TEnum>(string section, string key, Func<T, TEnum> get, Func<T, TEnum, T> set)
        where TEnum : struct, Enum
    {
        Add(section, key, get, set, v => v.ToString(),
            t => Enum.TryParse<TEnum>(t, true, out var v) && Enum.IsDefined(v) ? (true, v) : default);
    }

    public void List(string section, string key, Func<T, IReadOnlyList<string>> get,
        Func<T, IReadOnlyList<string>, T> set)
    {
        _entries.Add(new ListEntry { Section = section, Key = key, Get = get, Set = set });
    }

    /// <summary>
    ///     Reads the file on top of the defaults. A value that makes no sense keeps its default and is reported,
    ///     rather than stopping SRS or resetting the other settings.
    /// </summary>
    public T Load(ConfigFile file, T defaults, ICollection<string> problems)
    {
        var settings = defaults;
        foreach (var entry in _entries)
            if (!entry.TryLoad(file, ref settings))
                problems.Add($"[{entry.Section}] {entry.Key}: \"{file.Get(entry.Section, entry.Key)}\" isn't valid, " +
                             $"using {entry.Format(defaults)}");

        return settings;
    }

    /// <summary>Adds the settings the file doesn't have yet, so that people editing it can see them all.</summary>
    public void AddMissing(ConfigFile file, T settings)
    {
        foreach (var entry in _entries)
            if (file.Get(entry.Section, entry.Key) == null)
                entry.Save(file, settings);
    }

    public void SaveChanges(ConfigFile file, T old, T settings)
    {
        foreach (var entry in _entries)
            if (entry.Format(old) != entry.Format(settings))
                entry.Save(file, settings);
    }

    /// <summary>The given settings as key and text, as the server sends them to clients.</summary>
    public Dictionary<string, string> ToDictionary(T settings)
    {
        return _entries.ToDictionary(e => e.Key, e => e.Format(settings));
    }

    /// <summary>The reverse. Other keys, and values that make no sense, are ignored.</summary>
    public T Apply(T settings, IReadOnlyDictionary<string, string> values)
    {
        foreach (var entry in _entries)
            if (values.TryGetValue(entry.Key, out var text) && text != null)
                entry.TryParse(text, ref settings);

        return settings;
    }

    private void Add<TValue>(string section, string key, Func<T, TValue> get, Func<T, TValue, T> set,
        Func<TValue, string> format, Func<string, (bool, TValue)> parse)
    {
        _entries.Add(new ValueEntry<TValue>
            { Section = section, Key = key, Get = get, Set = set, ToText = format, Parse = parse });
    }

    /// <summary>The same words SharpConfig accepted.</summary>
    private static (bool, bool) ParseBool(string text)
    {
        return text.Trim().ToLowerInvariant() switch
        {
            "true" or "yes" or "on" or "y" or "1" => (true, true),
            "false" or "no" or "off" or "n" or "0" or "" => (true, false),
            _ => default
        };
    }

    private abstract class Entry
    {
        public required string Section { get; init; }
        public required string Key { get; init; }

        public abstract string Format(T settings);
        public abstract bool TryParse(string text, ref T settings);

        public virtual bool TryLoad(ConfigFile file, ref T settings)
        {
            var text = file.Get(Section, Key);
            return text == null || TryParse(text, ref settings);
        }

        public virtual void Save(ConfigFile file, T settings)
        {
            file.Set(Section, Key, Format(settings));
        }
    }

    private sealed class BaseEntry<TBase>(SettingsMap<TBase>.Entry entry) : Entry where TBase : class
    {
        public override string Format(T settings)
        {
            return entry.Format((TBase)(object)settings);
        }

        public override bool TryParse(string text, ref T settings)
        {
            var based = (TBase)(object)settings;
            var ok = entry.TryParse(text, ref based);
            settings = (T)(object)based;
            return ok;
        }
    }

    private sealed class ValueEntry<TValue> : Entry
    {
        public required Func<T, TValue> Get { get; init; }
        public required Func<T, TValue, T> Set { get; init; }
        public required Func<TValue, string> ToText { get; init; }
        public required Func<string, (bool, TValue)> Parse { get; init; }

        public override string Format(T settings)
        {
            return ToText(Get(settings));
        }

        public override bool TryParse(string text, ref T settings)
        {
            var (ok, value) = Parse(text);
            if (ok) settings = Set(settings, value);
            return ok;
        }
    }

    private sealed class ListEntry : Entry
    {
        public required Func<T, IReadOnlyList<string>> Get { get; init; }
        public required Func<T, IReadOnlyList<string>, T> Set { get; init; }

        public override string Format(T settings)
        {
            return string.Join("\n", Get(settings).Select(v => v.Length + ":" + v));
        }

        public override bool TryParse(string text, ref T settings)
        {
            throw new NotSupportedException();
        }

        public override bool TryLoad(ConfigFile file, ref T settings)
        {
            var text = file.Get(Section, Key);
            // a hand-edited list can be a single name without the braces
            if (text != null) settings = Set(settings, file.GetArray(Section, Key) ?? new[] { text });
            return true;
        }

        public override void Save(ConfigFile file, T settings)
        {
            file.SetArray(Section, Key, Get(settings));
        }
    }
}