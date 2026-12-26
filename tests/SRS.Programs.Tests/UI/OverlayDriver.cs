using System;
using System.Collections.Generic;
using System.Linq;

namespace SRS.Programs.Tests.UI;

/// <summary>An overlay as the recordings see it, whatever it is made with.</summary>
internal abstract class OverlayDriver : IDisposable
{
    /// <summary>The radios, the intercom and the transponder.</summary>
    public abstract IReadOnlyList<string> Groups { get; }

    public abstract double Height { get; }
    public abstract string Text { get; }

    /// <summary>Null for an overlay without that button.</summary>
    public virtual string Simultaneous => null;

    public abstract void Dispose();

    /// <summary>Shows how the radios are now, and waits until it does.</summary>
    public abstract void Refresh();

    public abstract bool IsShown(string group);

    /// <summary>Null when the group has no such part.</summary>
    public abstract OverlayPart Find(string group, string part);

    /// <summary>The number of the open tab, or null.</summary>
    public abstract int? Tab(string group);

    /// <summary>The names of the parts in the small overlay.</summary>
    protected static IReadOnlyList<string> SmallOverlay { get; } =
        Enumerable.Range(1, 5).Select(i => $"Radio{i}").Append("Intercom").Append("TransponderPanel").ToList();

    /// <summary>And in the AWACS overlay.</summary>
    protected static IReadOnlyList<string> AWACSOverlay { get; } =
        Enumerable.Range(1, 10).Select(i => $"radio{i}").Append("intercom").ToList();
}

/// <summary>Something in an overlay. What can be done to it is there only for what users can do.</summary>
internal sealed class OverlayPart
{
    public bool IsShown { get; init; }
    public bool IsEnabled { get; init; }

    /// <summary>What the user sees.</summary>
    public string Description { get; init; }

    public Action Press { get; init; }
    public Action<double> Drag { get; init; }
    public Action<int> SetNumber { get; init; }
    public Action<string> Type { get; init; }
    public Action Click { get; init; }
    public Action RightClick { get; init; }
}
