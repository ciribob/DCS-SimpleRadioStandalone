using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

/// <summary>Settings of one kind, held as an immutable record.</summary>
public interface ISettingsStore<T> where T : class
{
    /// <summary>
    ///     The settings now. Costs one reference read, so it's fine on the audio path; read it once per buffer or
    ///     packet, so that everything in it is decided by the same settings.
    /// </summary>
    T Current { get; }

    /// <summary>Raised after every change with the old and new settings, on the thread that made the change.</summary>
    event Action<T, T> Changed;

    /// <summary>The only way to change settings, e.g. Update(s => s with { Port = 5003 }).</summary>
    void Update(Func<T, T> change);
}