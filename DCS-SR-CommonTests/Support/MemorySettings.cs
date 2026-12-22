using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

/// <summary>Settings that aren't kept in a file.</summary>
public sealed class MemorySettings<T> : ISettingsStore<T> where T : class
{
    public MemorySettings(T settings)
    {
        Current = settings;
    }

    public T Current { get; private set; }
    public event Action<T, T> Changed;

    public void Update(Func<T, T> change)
    {
        var old = Current;
        Current = change(old);
        Changed?.Invoke(old, Current);
    }
}