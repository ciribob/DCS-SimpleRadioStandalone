using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using NLog;

namespace Installer;

/// <summary>Puts the files of a release where they belong, and removes them. Asks and shows nothing: what goes wrong is thrown.</summary>
internal sealed class Installation
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly string _from;
    private readonly Action<string> _report;

    /// <param name="from">The extracted release.</param>
    /// <param name="report">Told what happens.</param>
    public Installation(string from, Action<string> report)
    {
        _from = from;
        _report = report;
    }

    public void InstallProgram(string path)
    {
        try
        {
            CleanPreviousInstall(path);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error Cleaning Previous Install at {path}");
        }
        
        
        Logger.Info($"Installing SRS Program to {path}");
        _report($"Installing SRS at {path}");
        //sleep! WTF directory is lagging behind state here...
        Task.Delay(TimeSpan.FromMilliseconds(200)).Wait();

        _report($"Creating Directories at {path}");

        Logger.Info($"Creating Directories");
        CreateDirectory(path);

        //sleep! WTF directory is lagging behind state here...
        Task.Delay(TimeSpan.FromMilliseconds(200)).Wait();
        _report($"Copying Program Files at {path}");

        Logger.Info($"Copying binaries");

        try
        {
            File.Copy(_from + "\\Installer.exe", path + "\\Installer.exe", true);
        }
        catch (Exception)
        {
        }

        CopyUpdater(path);

        File.Copy(_from + "\\Examples.txt", path + "\\Examples.txt", true);
        File.Copy(_from + "\\Readme.txt", path + "\\Readme.txt", true);


        Logger.Info($"Copying directories");
        DirectoryCopy(_from + "\\Server", path + "\\Server");
        DirectoryCopy(_from + "\\ServerCommandLine-Windows", path + "\\ServerCommandLine-Windows");
        DirectoryCopy(_from + "\\ServerCommandLine-Linux", path + "\\ServerCommandLine-Linux");
        DirectoryCopy(_from + "\\Client", path + "\\Client");
        DirectoryCopy(_from + "\\ExternalAudio", path + "\\ExternalAudio");
        DirectoryCopy(_from + "\\Scripts", path + "\\Scripts");
        if (Directory.Exists(_from + "\\Licenses"))
            DirectoryCopy(_from + "\\Licenses", path + "\\Licenses");


        //Move old server.cfg
        try
        {
            if (File.Exists(path + "\\server.cfg"))
            {
                File.Move(path + "\\server.cfg", path + "\\Server\\server.cfg");
            }
        }
        catch (Exception)
        {
            // ignored
        }


        //Move any existing .cfg files
        MoveClientCfgs(path);
        //Move custom radios
        MoveCustomRadios(path);
        MoveCustomRadiosJson(path);
        MoveFavourites(path);
        MoveRecordings(path);

        Logger.Info($"Finished installing SRS Program to {path}");
    }

    public void InstallScripts(string path)
    {
        Logger.Info($"Installing Scripts to {path}");
        _report($"Creating Script folders @ {path}");
        //Scripts Path
        CreateDirectory(path + "\\Scripts");
        CreateDirectory(path + "\\Scripts\\Hooks");

        //Make Tech Path
        CreateDirectory(path + "\\Mods");
        CreateDirectory(path + "\\Mods\\Services");
        CreateDirectory(path + "\\Mods\\Services\\DCS-SRS");

        Task.Delay(TimeSpan.FromMilliseconds(100)).Wait();

        //Export.lua isn't used any more: RemoveScripts removes the line older versions added

        //Now sort out Scripts//Hooks folder contents
        Logger.Info($"Creating / installing Hooks & Mods / Services");
        _report($"Creating / installing Hooks & Mods/Services @ {path}");
        File.Copy(_from + "\\Scripts\\Hooks\\DCS-SRS-hook.lua",
            path + "\\Scripts\\Hooks\\DCS-SRS-hook.lua",
            true);

        DirectoryCopy(_from + "\\Scripts\\DCS-SRS", path + "\\Mods\\Services\\DCS-SRS");

        Logger.Info($"Scripts installed to {path}");

        _report($"Installed Hooks & Mods/Services @ {path}");
    }

    public void RemoveScripts(string dcsPath)
    {
        Logger.Info($"Removing the SRS scripts from {dcsPath}");

        var paths = FindValidDCSFolders(dcsPath);

        foreach (var path in paths)
        {
            _report($"Removing SRS at {path}");
            RemoveScriptsFrom(path);
        }
        
        Logger.Info($"Finished clearing scripts Post Mods ");
    }

    public static List<string> FindValidDCSFolders(string path)
    {
        Logger.Info($"Finding DCS Saved Games Path");
        var paths = new List<string>();

        if (path == null || path.Length == 0)
        {
            return paths;
        }

        foreach (var directory in Directory.EnumerateDirectories(path))
        {
            if (directory.ToUpperInvariant().Contains("DCS.") || directory.ToUpperInvariant().EndsWith("DCS") 
                                                     || directory.ToUpperInvariant().Contains("MCS.") 
                                                     || directory.ToUpperInvariant().EndsWith("MCS"))
            {
                //check for config/network.vault and options.lua
                var network = directory + "\\config\\network.vault";
                var config = directory + "\\config\\options.lua";
                if (File.Exists(network) || File.Exists(config))
                {
                    var split = directory.Split(Path.DirectorySeparatorChar);
                    if (!split.Last().ToUpperInvariant().Contains("SERVER") && !split.Last().ToUpperInvariant().Contains("DEDICATED"))
                    {
                        Logger.Info($"Found DCS Saved Games Path {directory}");
                        paths.Add(directory);
                    }
                    else
                    {
                        Logger.Info($"Found DCS Saved Games Path {directory} - Ignoring as its a Server path");
                    }
                }
            }
        }

        Logger.Info($"Finished Finding DCS Saved Games Path");

        return paths;
    }

    public static void InstallShortcuts(string path)
    {
        Logger.Info($"Adding SRS Shortcut");

        var shortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            "DCS-SRS Client.lnk");
        
        if(File.Exists(shortcutPath))
            File.Delete(shortcutPath);

        Logger.Info(
            $"Adding SRS Shortcut {path + "Client\\SR-ClientRadio.exe"} - {shortcutPath} - Working Directory{
                path + "\\Client"}");

        ShortcutHelper.CreateShortcut(shortcutPath, path + "\\Client\\SR-ClientRadio.exe", path + "\\Client", "",
            "",
            ShortcutHelper.ShortcutWindowStyles.WshNormalFocus, "DCS-SimpleRadio Standalone Client");
    }

    public static void RemoveShortcuts()
    {
        Logger.Info($"Removed SRS Shortcut");
        string shortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            "DCS-SRS Client.lnk");

        DeleteFileIfExists(shortcutPath);
    }

    private void CleanPreviousInstall(string programPath)
    {
        Logger.Info($"Removed SRS program files at {programPath}");
        _report($"Removing SRS at {programPath}");
        
        if (Directory.Exists(programPath))
        {
            DeleteFileIfExists(programPath + "\\Server\\serverlog.txt");
            DeleteFileIfExists(programPath + "\\Server\\SRS-Server.exe");

            DeleteFileIfExists(programPath + "\\ServerCommandLine-Windows\\SRS-Server-Commandline.exe");
            DeleteFileIfExists(programPath + "\\ServerCommandLine-Windows\\serverlog.txt");

            DeleteFileIfExists(programPath + "\\ServerCommandLine-Linux\\SRS-Server-Commandline");

            DeleteDirectory(programPath + "\\ExternalAudio");

            DeleteDirectory(programPath + "\\Scripts");

            DeleteDirectory(programPath + "\\AudioEffects");
            DeleteDirectory(programPath + "\\zh-CN");

            DeleteDirectory(programPath + "\\Client\\AudioEffects\\Ambient");
            DeleteDirectory(programPath + "\\Client\\RadioModels");
            DeleteDirectory(programPath + "\\Client\\StationModels");
            DeleteDirectory(programPath + "\\Client\\runtimes");
            DeleteFileIfExists(programPath + "\\Client\\awacs-radios.json");
            DeleteFileIfExists(programPath + "\\Client\\clientlog.txt");
            DeleteFileIfExists(programPath + "\\Client\\libmp3lame.dll");
            DeleteFileIfExists(programPath + "\\Client\\opus.dll");
            DeleteFileIfExists(programPath + "\\Client\\sni.dll");
            DeleteFileIfExists(programPath + "\\Client\\sndfile.dll");
            DeleteFileIfExists(programPath + "\\Client\\speexdsp.dll");
            DeleteFileIfExists(programPath + "\\Client\\SR-ClientRadio.exe");
            DeleteFileIfExists(programPath + "\\Client\\WebRtcVad.dll");

            //Old structure
            DeleteFileIfExists(programPath + "\\SR-ClientRadio.exe");
            DeleteFileIfExists(programPath + "\\DCS-SR-ExternalAudio.exe");
            DeleteFileIfExists(programPath + "\\grpc_csharp_ext.x64.dll");
            DeleteFileIfExists(programPath + "\\WebRtcVad.dll");
            DeleteFileIfExists(programPath + "\\libmp3lame.32.dll");
            DeleteFileIfExists(programPath + "\\libmp3lame.64.dll");
            DeleteFileIfExists(programPath + "\\opus.dll");
            DeleteFileIfExists(programPath + "\\speexdsp.dll");
            DeleteFileIfExists(programPath + "\\awacs-radios.json");
            DeleteFileIfExists(programPath + "\\SR-Server.exe");
            DeleteFileIfExists(programPath + "\\serverlog.txt");
            DeleteFileIfExists(programPath + "\\clientlog.txt");
        }
    }

    private void RemoveScriptsFrom(string path)
    {
        Logger.Info($"Removing SRS Scripts at {path}");
        //SCRIPTS folder
        if (File.Exists(path + "\\Scripts\\Export.lua"))
        {
            var contents = File.ReadAllText(path + "\\Scripts\\Export.lua");

            if (contents.Contains("SimpleRadioStandalone.lua"))
            {
                var lines = contents.Split('\n');

                StringBuilder sb = new StringBuilder();

                foreach (var line in lines)
                {
                    if (!line.Contains("SimpleRadioStandalone.lua") && line.Trim().Length > 0)
                    {
                        sb.Append(line);
                        sb.Append("\n");
                    }
                    else
                    {
                        Logger.Info($"Removed SRS Scripts from Export.lua");
                    }
                }

                File.WriteAllText(path + "\\Scripts\\Export.lua", sb.ToString(), new UTF8Encoding(false, true));
            }
        }

        Logger.Info($"Removed Hooks file");
        //Hooks Folder
        DeleteFileIfExists(path + "\\Scripts\\Hooks\\DCS-SRS-Hook.lua");

        //MODs folder
        if (Directory.Exists(path + "\\Mods\\Services\\DCS-SRS"))
        {
            Logger.Info($"Removed Mods/Services/DCS-SRS folder");
            Directory.Delete(path + "\\Mods\\Services\\DCS-SRS", true);
        }

        Logger.Info($"Finished Removing Mods/Services & Scripts for SRS");
    }

    /// <summary>With -wait, the updater still runs. Windows lets a running program be renamed, but not replaced.</summary>
    private void CopyUpdater(string path)
    {
        var updater = path + "\\SRS-AutoUpdater.exe";
        var old = updater + ".old";
        try
        {
            File.Delete(old);
        }
        catch (Exception)
        {
            // it runs too
        }

        try
        {
            File.Copy(_from + "\\SRS-AutoUpdater.exe", updater, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Info("The updater is running: renaming it");
            File.Move(updater, old, true);
            File.Copy(_from + "\\SRS-AutoUpdater.exe", updater, true);
        }
    }

    private static void MoveClientCfgs(string path)
    {
        var files = Directory.GetFiles(path, "*.cfg");

        foreach (var file in files)
        {
            if (!file.ToLowerInvariant().Contains("server.cfg"))
            {
                try
                {
                    if (!File.Exists(path + "\\Client\\" + Path.GetFileName(file)))
                        File.Move(file, path + "\\Client\\" + Path.GetFileName(file));
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Error moving Client Configs {file}");
                }
            }
        }
    }

    private static void MoveCustomRadios(string path)
    {
        var files = Directory.GetFiles(path, "*.txt");

        foreach (var file in files)
        {
            if (!file.ToLowerInvariant().Contains("examples.txt") &&
                !file.ToLowerInvariant().Contains("readme.txt"))
            {
                try
                {
                    if (!File.Exists(path + "\\Client\\" + Path.GetFileName(file)))
                        File.Move(file, path + "\\Client\\" + Path.GetFileName(file));
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Error moving custom radio file {file}");
                }
            }
        }
    }

    private static void MoveCustomRadiosJson(string path)
    {
        var files = Directory.GetFiles(path, "*.json");

        foreach (var file in files)
        {
            try
            {
                if (!File.Exists(path + "\\Client\\" + Path.GetFileName(file)))
                    File.Move(file, path + "\\Client\\" + Path.GetFileName(file));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Error moving custom radio json files {file}");
            }
        }
    }

    private static void MoveFavourites(string path)
    {
        var files = Directory.GetFiles(path, "*.csv");

        foreach (var file in files)
        {
            try
            {
                if (!File.Exists(path + "\\Client\\" + Path.GetFileName(file)))
                    File.Move(file, path + "\\Client\\" + Path.GetFileName(file));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Error moving favourites file {file}");
            }
        }
    }

    private static void MoveRecordings(string path)
    {
        if(Directory.Exists(path+"\\Recordings") && !Directory.Exists(path+"\\Client\\Recordings"))
        {
            try
            {
                Directory.Move(path+"\\Recordings", path+"\\Client\\Recordings");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Error moving Recordings");
            }
        }
    }

    private static void DeleteFileIfExists(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
            }
        }
    }

    private static void DeleteDirectory(string target_dir)
    {
        if (Directory.Exists(target_dir))
        {
            Directory.Delete(target_dir, true);
        }
    }

    private static void DirectoryCopy(string sourceDirName, string destDirName)
    {
        // Get the subdirectories for the specified directory.
        DirectoryInfo dir = new DirectoryInfo(sourceDirName);

        if (!dir.Exists)
        {
            throw new DirectoryNotFoundException(
                "Source directory does not exist or could not be found: "
                + sourceDirName);
        }

        DirectoryInfo[] dirs = dir.GetDirectories();
        // If the destination directory doesn't exist, create it.
        if (!Directory.Exists(destDirName))
        {
            CreateDirectory(destDirName);
        }

        // Get the files in the directory and copy them to the new location.
        FileInfo[] files = dir.GetFiles();
        foreach (FileInfo file in files)
        {
            string temppath = Path.Combine(destDirName, file.Name);
            file.CopyTo(temppath, true);
        }

        // If copying subdirectories, copy them and their contents to new location.
        foreach (DirectoryInfo subdir in dirs)
        {
            string temppath = Path.Combine(destDirName, subdir.Name);
            DirectoryCopy(subdir.FullName, temppath);
        }
    }

    private static void CreateDirectory(string path)
    {
        if (!Directory.Exists(path))
        {
            var dir = Directory.CreateDirectory(path);

            dir.Refresh();
            //sleep! WTF directory is lagging behind state here...
            Task.Delay(TimeSpan.FromMilliseconds(200)).Wait();
            try
            {
                var dSecurity = dir.GetAccessControl();
                if (WindowsIdentity.GetCurrent().Owner != null)
                {
                    dSecurity.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().Owner,
                        FileSystemRights.Modify,
                        InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit,
                        PropagationFlags.None, AccessControlType.Allow));
                }

                if (WindowsIdentity.GetCurrent().User != null)
                {
                    dSecurity.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,
                        FileSystemRights.Modify,
                        InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit,
                        PropagationFlags.None, AccessControlType.Allow));
                }

                dir.SetAccessControl(dSecurity);
                dir.Refresh();
            }
            catch (Exception ex)
            {
                Logger.Warn($"Unable to set permissions on path ${path}", ex);
            }
        }

        //sometimes it says directory created and its not!
        do
        {
            Task.Delay(TimeSpan.FromMilliseconds(50)).Wait();
        } while (!Directory.Exists(path));

        Task.Delay(TimeSpan.FromMilliseconds(100)).Wait();
    }
}
