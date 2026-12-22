using System;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

/// <summary>
///     Golden-file assertions: compares output with a file checked in next to the test, under Golden\.
///     A missing golden file, or a different one with SRS_UPDATE_GOLDEN=1, is written instead (and fails, so a new or
///     changed golden file is always reviewed before it is committed).
/// </summary>
public static class Golden
{
    private static bool Updating =>
        Environment.GetEnvironmentVariable("SRS_UPDATE_GOLDEN") is "1" or "true";

    public static void AssertText(string name, string actual, [CallerFilePath] string testFile = "")
    {
        actual = Normalise(actual);
        var path = PathFor(name, testFile);

        var expected = File.Exists(path) ? Normalise(File.ReadAllText(path)) : null;
        if (expected == actual) return;

        if (Updating || expected == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            Assert.Fail($"Golden file written: {path}. Review it, then run the test again.");
        }

        Assert.Fail($"Output differs from golden file {path}.\nExpected:\n{expected}\nActual:\n{actual}\n" +
                    "If the change is intended, rerun with SRS_UPDATE_GOLDEN=1 and review the diff.");
    }

    /// <summary>Binary output, stored as hex, 32 bytes per line, so diffs stay readable.</summary>
    public static void AssertBytes(string name, ReadOnlySpan<byte> actual, [CallerFilePath] string testFile = "")
    {
        AssertText(name, ToHex(actual), testFile);
    }

    public static byte[] ReadBytes(string name, [CallerFilePath] string testFile = "")
    {
        var hex = File.ReadAllText(PathFor(name, testFile)).Replace("\r", "").Replace("\n", "");
        return Convert.FromHexString(hex);
    }

    public static string ReadText(string name, [CallerFilePath] string testFile = "")
    {
        return Normalise(File.ReadAllText(PathFor(name, testFile)));
    }

    private static string ToHex(ReadOnlySpan<byte> bytes)
    {
        var hex = Convert.ToHexString(bytes);
        var lines = new System.Text.StringBuilder();
        for (var i = 0; i < hex.Length; i += 64)
            lines.Append(hex, i, Math.Min(64, hex.Length - i)).Append('\n');
        return lines.ToString();
    }

    private static string PathFor(string name, string testFile)
    {
        var sourceDir = Path.GetDirectoryName(testFile)!;
        if (Directory.Exists(sourceDir)) return Path.Combine(sourceDir, "Golden", name);

        // deterministic CI builds map source paths (e.g. to /_/), so use the copy in the output folder instead
        var normalised = testFile.Replace('\\', '/');
        var project = Array.Find(new[] { "/DCS-SR-CommonTests/", "/DCS-SR-ClientTests/" }, normalised.Contains)!;
        var relative = Path.GetDirectoryName(
            normalised[(normalised.IndexOf(project, StringComparison.Ordinal) + project.Length)..])!;
        return Path.Combine(AppContext.BaseDirectory, relative, "Golden", name);
    }

    private static string Normalise(string text)
    {
        return text.Replace("\r\n", "\n").TrimEnd('\n') + "\n";
    }
}
