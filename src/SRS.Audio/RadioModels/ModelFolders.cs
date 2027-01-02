using System;
using System.Collections.Generic;
using System.IO;

namespace SRS.Audio.RadioModels;

/// <summary>Where models are.</summary>
internal static class ModelFolders
{
    /// <summary>
    ///     What comes with SRS is beside the program; the user's own may also be where their settings are. Later ones win.
    /// </summary>
    public static IReadOnlyList<string> Of(string kind)
    {
        return
        [
            Path.Combine(AppContext.BaseDirectory, kind),
            Path.Combine(AppContext.BaseDirectory, kind + "Custom"),
            Path.Combine(Directory.GetCurrentDirectory(), kind + "Custom")
        ];
    }
}
