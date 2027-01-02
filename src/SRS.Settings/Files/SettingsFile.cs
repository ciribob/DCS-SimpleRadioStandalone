using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using NLog;

namespace SRS.Settings.Files;

/// <summary>
///     A .cfg file on disk. Changes are saved a moment later in the background, so a burst of them is one write and
///     nobody waits for the disk; Flush and Dispose save at once. A crash can't leave half a file behind.
/// </summary>
public sealed class SettingsFile : IDisposable
{
    /// <summary>Raise this when the meaning of something in the files changes, and add the step that converts it.</summary>
    private const int FormatVersion = 2;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly ConfigFile _config;
    private readonly bool _inMemory;
    private readonly bool _backUpFirst;
    private readonly object _saveLock = new();
    private readonly Timer _timer;
    private volatile bool _disposed;
    private int _failures;
    private string? _saved;

    /// <param name="path">Read now if it exists.</param>
    /// <param name="versionSection">The section to keep the version of the file format in.</param>
    /// <param name="versionKey">And its key.</param>
    public SettingsFile(string path, string versionSection, string versionKey) : this(Path.GetFullPath(path),
        ReadText(Path.GetFullPath(path)), versionSection, versionKey, false)
    {
    }

    private SettingsFile(string fullPath, string? text, string versionSection, string versionKey, bool inMemory)
    {
        FullPath = fullPath;
        _inMemory = inMemory;
        IsNew = text == null;
        _config = ConfigFile.Parse(text ?? "");
        _saved = text;

        if (_config.Problems.Count > 0)
        {
            Logger.Error($"{(_inMemory ? "The settings" : FullPath)} has lines that can't be read. They are left out, and the file is kept as " +
                         $"{FullPath}.bak:\n{string.Join("\n", _config.Problems)}");
            Copy(FullPath + ".bak", true);
        }

        int.TryParse(_config.Get(versionSection, versionKey), NumberStyles.Integer, CultureInfo.InvariantCulture,
            out var version);
        _backUpFirst = !IsNew && version < FormatVersion;
        if (version < FormatVersion)
            _config.Set(versionSection, versionKey, FormatVersion.ToString(CultureInfo.InvariantCulture));

        _timer = new Timer(_ => Save(), null, Timeout.Infinite, Timeout.Infinite);
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    /// <summary>Empty for one in memory.</summary>
    public string FullPath { get; }

    /// <summary>Everything in it, as it is or will be in the file.</summary>
    public string Text => Read(c => c.ToString());

    /// <summary>The file didn't exist.</summary>
    public bool IsNew { get; }

    /// <summary>One that is never saved.</summary>
    /// <param name="text">What is in it at first.</param>
    public static SettingsFile InMemory(string versionSection, string versionKey, string text = "")
    {
        return new SettingsFile("", text, versionSection, versionKey, true);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        _timer.Dispose();
        Save();
    }

    public TResult Read<TResult>(Func<ConfigFile, TResult> read)
    {
        lock (_config)
        {
            return read(_config);
        }
    }

    public void Change(Action<ConfigFile> change)
    {
        lock (_config)
        {
            change(_config);
        }

        if (!_disposed) _timer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Saves now if anything changed.</summary>
    public void Flush()
    {
        Save();
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        Save();
    }

    private static string? ReadText(string path)
    {
        for (var attempt = 0;; attempt++)
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (IOException) when (attempt < 10)
            {
                Thread.Sleep(200); // someone else is just writing it
            }
    }

    private void Save()
    {
        if (_inMemory) return;

        lock (_saveLock)
        {
            var text = Read(c => c.ToString());
            if (text == _saved) return;

            try
            {
                // so that going back to an older SRS loses nothing
                if (_backUpFirst) Copy(FullPath + ".old-format.bak", false);

                Write(text);
                _saved = text;
                _failures = 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Logger.Error(e, $"Unable to save settings to {FullPath}");
                // e.g. open in another program for a moment
                if (++_failures <= 5 && !_disposed) _timer.Change(RetryDelay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private void Write(string text)
    {
        var encoding = new UTF8Encoding(false);
        // the file itself may be a link to somewhere else
        var target = File.Exists(FullPath) ? File.ResolveLinkTarget(FullPath, true)?.FullName ?? FullPath : FullPath;
        var temporary = target + ".tmp";
        try
        {
            File.WriteAllText(temporary, text, encoding);
            if (File.Exists(target))
                File.Replace(temporary, target, null); // keeps the file's permissions
            else
                File.Move(temporary, target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // e.g. a folder we can't create files in, or a single file mounted into a container
            Logger.Debug(e, $"Can't replace {target}, writing to it directly");
            File.WriteAllText(target, text, encoding);
            File.Delete(temporary);
        }
    }

    private void Copy(string to, bool overwrite)
    {
        try
        {
            if (File.Exists(FullPath) && (overwrite || !File.Exists(to))) File.Copy(FullPath, to, overwrite);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Logger.Error(e, $"Unable to back up {FullPath} to {to}");
        }
    }
}