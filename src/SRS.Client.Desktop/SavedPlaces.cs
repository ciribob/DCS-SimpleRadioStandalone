using System;
using System.Collections.Generic;
using NLog;
using SRS.Client.ViewModels;
using SRS.Settings;

namespace SRS.Client.Desktop;

/// <summary>Where the windows were last time.</summary>
public static class SavedPlaces
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>Windows that were on a screen that is gone go to the first corner, unless the user doesn't want that.</summary>
    /// <param name="isOnScreen">Whether anything can be seen there.</param>
    /// <param name="left">The first corner.</param>
    /// <returns>Which windows were moved.</returns>
    public static IReadOnlyList<string> Check(ISettingsStore<AppSettings> settings, Func<double, double, bool> isOnScreen,
        double left, double top)
    {
        if (settings.Current.DisableWindowVisibilityCheck)
        {
            Logger.Info("Window visibility check is disabled, skipping");
            return [];
        }

        var moved = new List<string>();
        var saved = settings.Current;
        if (IsGone("main window", saved.ClientX, saved.ClientY))
            settings.Update(s => s with { ClientX = left + 50, ClientY = top + 50 });
        if (IsGone("radio overlay", saved.RadioX, saved.RadioY))
            settings.Update(s => s with { RadioX = left + 100, RadioY = top + 100 });
        if (IsGone("AWACS overlay", saved.AWACSX, saved.AWACSY))
            settings.Update(s => s with { AWACSX = left + 100, AWACSY = top + 100 });
        return moved;

        bool IsGone(string window, double x, double y)
        {
            if (isOnScreen(x, y)) return false;

            Logger.Warn($"The {window} was at {x}, {y}, where there is no screen now. It goes to the first corner");
            moved.Add(window);
            return true;
        }
    }
}
