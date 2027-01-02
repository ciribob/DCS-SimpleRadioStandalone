using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using Microsoft.Win32;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using Application = System.Windows.Application;
using File = System.IO.File;
using MessageBox = System.Windows.MessageBox;

namespace Installer
{
    /// <summary>
    ///     Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow
    {
        private readonly List<ClosedServer> _closedServers = new List<ClosedServer>();
        private const string REG_PATH = "HKEY_CURRENT_USER\\SOFTWARE\\DCS-SR-Standalone";

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private readonly string _currentDirectory;
        private readonly UpdateOptions _options = UpdateOptions.Parse(Environment.GetCommandLineArgs().Skip(1));
        private ProgressBarDialog _progressBarDialog = null;

        public MainWindow()
        {
            SetupLogging();
            InitializeComponent();

            var assembly = Assembly.GetEntryAssembly();
            var version = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                          ?? assembly?.GetName().Version?.ToString();

            Title = Properties.Resources.Title;
            intro.Content = Properties.Resources.intro + " v" + version;
            step2.Content = Properties.Resources.step2;
            srPathButton.Content = Properties.Resources.srPathButton;
            step3.Content = Properties.Resources.step3;
            dcsPathButton.Content = Properties.Resources.dcsPathButton;
            InstallButton.Content = Properties.Resources.InstallButton;
            RemoveButton.Content = Properties.Resources.RemoveButton;
            step4.Content = Properties.Resources.step4;
            InstallScriptsCheckbox.Content = Properties.Resources.InstallScriptsCheckbox;
            CreateStartMenuShortcut.Content = Properties.Resources.CreateStartMenuShortcut;
            ServerNote.Text = Properties.Resources.ServerNote;

            //allows click and drag anywhere on the window
            containerPanel.MouseLeftButtonDown += GridPanel_MouseLeftButtonDown;

            var srPathStr = ReadPath("SRPathStandalone");
            if (srPathStr != "")
            {
                srPath.Text = srPathStr;
            }

            var scriptsPath = ReadPath("ScriptsPath");
            if (scriptsPath != "")
            {
                dcsScriptsPath.Text = scriptsPath;
            }
            else
            {
                dcsScriptsPath.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) +
                                      "\\Saved Games\\";
            }

            //To get the location the assembly normally resides on disk or the install directory
            var currentPath = GetWorkingDirectory();

            if (currentPath.StartsWith("file:\\"))
            {
                currentPath = currentPath.Replace("file:\\", "");
            }

            _currentDirectory = currentPath;

            Logger.Info("Listing Files / Directories for: " + _currentDirectory);
            ListFiles(_currentDirectory);
            Logger.Info("Finished Listing Files / Directories");

            if (!CheckExtracted())
            {
                if (_options.IsServer) Environment.Exit(1);

                MessageBox.Show(
                    Properties.Resources.MsgBoxExtractedText,
                    Properties.Resources.MsgBoxExtracted,
                    MessageBoxButton.OK, MessageBoxImage.Error);

                Logger.Warn("Files missing from Installation Directory");

                Environment.Exit(0);

                return;
            }

            new Action(async () =>
            {
                await Task.Delay(1).ConfigureAwait(false);

                if (((App)Application.Current).Arguments.Length > 0)
                {
                    if (_options.IsUpdate && !_options.IsServer)
                    {
                        Application.Current.Dispatcher?.Invoke(() =>
                            {
                                Logger.Info("Silent Installer Running");
                                var result = MessageBox.Show(
                                    Properties.Resources.MsgBoxChangeText,
                                    Properties.Resources.MsgBoxChange,
                                    MessageBoxButton.YesNo, MessageBoxImage.Information);

                                if (result == MessageBoxResult.Yes)
                                {
                                }
                                else
                                {
                                    InstallScriptsCheckbox.IsChecked = true;
                                    InstallReleaseButton(null, null);
                                }
                            }
                        ); //end-invoke
                    }
                    else if (_options.IsUpdate && _options.IsServer)
                    {
                        Application.Current.Dispatcher?.Invoke(() =>
                            {
                                var path = _options.Path;
                                Logger.Info("Silent Server Installer Running - " + path);

                                srPath.Text = path;
                                InstallScriptsCheckbox.IsChecked = false;
                                InstallReleaseButton(null, null);
                            }
                        ); //end-invoke
                    }
                }
            }).Invoke();
        }

        private bool CheckExtracted()
        {
            return File.Exists(_currentDirectory + "\\Client\\opus.dll")
                   && File.Exists(_currentDirectory + "\\Client\\sndfile.dll")
                   && File.Exists(_currentDirectory + "\\Client\\awacs-radios.json")
                   && File.Exists(_currentDirectory + "\\Client\\SR-ClientRadio.exe")
                   && File.Exists(_currentDirectory + "\\Scripts\\DCS-SRS\\Scripts\\DCS-SimpleRadioStandalone.lua")
                   && File.Exists(_currentDirectory + "\\Server\\SRS-Server.exe");
        }


        private void SetupLogging()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string logFilePath = Path.Combine(baseDirectory, "installer-log.txt");
            string oldLogFilePath = Path.Combine(baseDirectory, "install-log.old.txt");

            FileInfo logFileInfo = new FileInfo(logFilePath);
            // Cleanup logfile if > 100MB, keep one old file copy
            if (logFileInfo.Exists && logFileInfo.Length >= 104857600)
            {
                if (File.Exists(oldLogFilePath))
                {
                    try
                    {
                        File.Delete(oldLogFilePath);
                    }
                    catch (Exception)
                    {
                    }
                }

                try
                {
                    File.Move(logFilePath, oldLogFilePath);
                }
                catch (Exception)
                {
                }
            }

            var config = new LoggingConfiguration();

            var fileTarget = new FileTarget();

            fileTarget.FileName = "${basedir}/installer-log.txt";
            fileTarget.Layout =
                @"${longdate} | ${logger} | ${message} ${exception:format=toString,Data:maxInnerExceptionLevel=2}";

            var wrapper = new AsyncTargetWrapper(fileTarget, 5000, AsyncTargetWrapperOverflowAction.Discard);
            config.AddTarget("file", wrapper);

#if DEBUG
            config.LoggingRules.Add(new LoggingRule("*", LogLevel.Debug, fileTarget));
#else
            config.LoggingRules.Add(new LoggingRule("*", LogLevel.Info, fileTarget));
#endif

            LogManager.Configuration = config;
        }

        private void ShowDCSWarning()
        {
            MessageBox.Show(
                Properties.Resources.MsgBoxDCSText,
                Properties.Resources.MsgBoxDCS,
                MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private async void InstallReleaseButton(object sender, RoutedEventArgs e)
        {
            var dcScriptsPath = dcsScriptsPath.Text;
            if ((bool)!InstallScriptsCheckbox.IsChecked)
            {
                dcScriptsPath = null;
            }
            else
            {
                var paths = Installation.FindValidDCSFolders(dcScriptsPath);

                if (paths.Count == 0)
                {
                    MessageBox.Show(
                        Properties.Resources.MsgBoxFolderText,
                        Properties.Resources.MsgBoxFolder,
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (IsDCSRunning())
                {
                    ShowDCSWarning();
                    return;
                }
            }

            InstallButton.IsEnabled = false;
            RemoveButton.IsEnabled = false;

            InstallButton.Content = Properties.Resources.InstallButton;

            _progressBarDialog = new ProgressBarDialog();
            _progressBarDialog.Owner = this;
            _progressBarDialog.Show();

            var srsPath = srPath.Text;

            var shortcut = CreateStartMenuShortcut.IsChecked ?? true;

            new Action(async () =>
            {
                int result = await Task.Run<int>(() => InstallRelease(srsPath, dcScriptsPath, shortcut));
                if (result == 0)
                {
                    Application.Current.Dispatcher.Invoke(() =>
                        {
                            InstallButton.IsEnabled = true;
                            RemoveButton.IsEnabled = true;
                            InstallButton.Content = "Install";
                        }
                    ); //end-invoke
                    _progressBarDialog.UpdateProgress(true, "Error");
                }
                else if (result == 1)
                {
                    _progressBarDialog.UpdateProgress(true, "Installed SRS Successfully!");

                    Logger.Info($"Installed SRS Successfully!");

                    //open to installation location
                    // Process.Start("explorer.exe", srPath.Text);
                    Environment.Exit(0);
                }
                else
                {
                    _progressBarDialog.UpdateProgress(true, "Error with Installation");

                    // nobody is there to close a message, and it would stop the next update
                    if (_options.IsServer) Environment.Exit(1);

                    MessageBox.Show(
                        Properties.Resources.MsgBoxInstallErrorText,
                        Properties.Resources.MsgBoxInstallError,
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    //TODO fix process start
                    Process.Start(new ProcessStartInfo("https://discord.gg/baw7g3t")
                        { UseShellExecute = true });
                    Process.Start("explorer.exe", GetWorkingDirectory());
                    Environment.Exit(0);
                }
            }).Invoke();
        }

        private int InstallRelease(string srPath, string dcsScriptsPath, bool shortcut)
        {
            try
            {
                QuitSimpleRadio(srPath);
                var installation = new Installation(_currentDirectory, Report);

                var paths = new List<string>();
                if (dcsScriptsPath != null)
                {
                    paths = Installation.FindValidDCSFolders(dcsScriptsPath);

                    if (paths.Count == 0)
                    {
                        MessageBox.Show(
                            Properties.Resources.MsgBoxFolderText,
                            Properties.Resources.MsgBoxFolder,
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return 0;
                    }

                    if (IsDCSRunning())
                    {
                        MessageBox.Show(
                            Properties.Resources.MsgBoxDCSText,
                            Properties.Resources.MsgBoxDCS,
                            MessageBoxButton.OK, MessageBoxImage.Error);

                        Logger.Warn("DCS is Running - Installer stopped");

                        return 0;
                    }

                    Logger.Info($"Installing - Paths: \nProgram:{srPath} \nDCS:{dcsScriptsPath} ");

                    installation.RemoveScripts(dcsScriptsPath);

                    foreach (var path in paths)
                    {
                        installation.InstallScripts(path);
                    }
                }
                else
                {
                    Logger.Info($"Installing - Paths: \nProgram:{srPath} DCS: NO PATH - NO SCRIPTS");
                }

                //install program
                installation.InstallProgram(srPath);

                WritePath(srPath, "SRPathStandalone");

                if (dcsScriptsPath != null)
                    WritePath(dcsScriptsPath, "ScriptsPath");

                if (shortcut)
                {
                    Installation.InstallShortcuts(srPath);
                }

                InstallVCRedist();

                if (dcsScriptsPath != null)
                {
                    string message = Properties.Resources.MsgBoxInstallSuccessText;

                    foreach (var path in paths)
                    {
                        message += ("\n" + path);
                    }

                    MessageBox.Show(message, Properties.Resources.MsgBoxInstallTitle,
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    if (_options.IsServer)
                    {
                        if (_closedServers.Count > 0)
                        {
                            StartClosedServers();
                        }
                        else if (_options.Restart)
                        {
                            StartServer(srPath);
                        }

                        return 1;
                    }
                    else
                    {
                        string message = Properties.Resources.MsgBoxInstallSuccessText2;

                        MessageBox.Show(message, Properties.Resources.MsgBoxInstallTitle,
                            MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }


                return 1;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error Running Installer");

                // nobody is there to do it
                if (_options.IsServer) StartClosedServers();


                return -1;
            }
        }

        private void Report(string what)
        {
            _progressBarDialog.UpdateProgress(false, what);
        }

        private void StartClosedServers()
        {
            foreach (var server in _closedServers)
            {
                try
                {
                    server.Start();
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Unable to start a server again");
                }
            }

            _closedServers.Clear();
        }

        private void StartServer(string path)
        {
            Logger.Info($"Starting SRS Server - Paths: \nProgram:{path} ");
            ProcessStartInfo procInfo = new ProcessStartInfo
            {
                WorkingDirectory = path + "\\Server", // its server.cfg is there
                FileName = (path + "\\Server\\" + "srs-server.exe"),
                UseShellExecute = false
            };
            Process.Start(procInfo);
        }

        private string GetWorkingDirectory()
        {
            return new FileInfo(AppContext.BaseDirectory).Directory.ToString();
        }

        private void InstallVCRedist()
        {
            _progressBarDialog.UpdateProgress(false, $"Installing VC Redist x64");
            Process.Start(GetWorkingDirectory() + "\\VC_redist.x64.exe",
                "/install /norestart /quiet /log \"vc_redist_2017_x64.log\"");
            _progressBarDialog.UpdateProgress(false, $"Finished installing VC Redist x64");
        }

        static void ListFiles(string sDir)
        {
            try
            {
                foreach (string d in Directory.GetDirectories(sDir))
                {
                    foreach (string f in Directory.GetFiles(d))
                    {
                        Logger.Info(f);
                    }

                    ListFiles(d);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error listing files");
            }
        }

        private static string ReadPath(string key)
        {
            var srPath = (string)Registry.GetValue(REG_PATH,
                key,
                "");

            return srPath ?? "";
        }

        private static void WritePath(string path, string key)
        {
            Registry.SetValue(REG_PATH,
                key,
                path);
        }


        private static void DeleteRegKeys()
        {
            try
            {
                Registry.SetValue(REG_PATH,
                    "SRPathStandalone",
                    "");
                Registry.SetValue(REG_PATH,
                    "ScriptsPath",
                    "");
            }
            catch (Exception)
            {
            }

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey("SOFTWARE", true))
                {
                    key.DeleteSubKeyTree("DCS-SimpleRadioStandalone", false);
                    key.DeleteSubKeyTree("DCS-SR-Standalone", false);
                }
            }
            catch (Exception)
            {
            }
        }

        private void QuitSimpleRadio(string installingTo = null)
        {
            Logger.Info($"Closing SRS Client & Server");
#if !DEBUG
            foreach (var clsProcess in Process.GetProcesses())
            {
                var name = clsProcess.ProcessName.ToLower().Trim();

                if (name.StartsWith("sr-server") || name.StartsWith("sr-client"))
                {
                    Logger.Info($"Found & Terminating {clsProcess.ProcessName}");
                    clsProcess.Kill();
                    clsProcess.WaitForExit(5000);
                    clsProcess.Dispose();
                }
                else if (installingTo != null && (name.StartsWith("srs-server") || name.StartsWith("dcs-sr-externalaudio")) &&
                         IsInFolder(clsProcess, installingTo))
                {
                    // They would block their files. Servers in other folders aren't updated, so they keep running
                    Logger.Info($"Found & Closing {clsProcess.ProcessName}");
                    if (name.StartsWith("srs-server")) _closedServers.Add(new ClosedServer(clsProcess));

                    if (!clsProcess.CloseMainWindow() || !clsProcess.WaitForExit(5000))
                    {
                        clsProcess.Kill();
                        clsProcess.WaitForExit(5000);
                    }

                    clsProcess.Dispose();
                }
            }

            Logger.Info($"Closed SRS Client & Server");
#endif
        }

        private static bool IsInFolder(Process process, string folder)
        {
            try
            {
                var fullFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;

                return process.MainModule?.FileName.StartsWith(fullFolder, StringComparison.OrdinalIgnoreCase) == true;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, $"Unable to see where {process.ProcessName} runs from");
                return false;
            }
        }

        private bool IsDCSRunning()
        {
            foreach (var clsProcess in Process.GetProcesses())
            {
                if (clsProcess.ProcessName.ToLower().Trim().Equals("dcs"))
                {
                    return true;
                    // bool suspended = true;
                    // foreach (var thread in clsProcess.Threads)
                    // {
                    //     var t = (System.Diagnostics.ProcessThread)thread;
                    //
                    //     if (t.ThreadState == ThreadState.Wait && t.WaitReason == ThreadWaitReason.Suspended)
                    //     {
                    //         Logger.Info($"DCS thread is suspended");
                    //     }
                    //     else
                    //     {
                    //         Logger.Info($"DCS thread is not suspended");
                    //         suspended = false;
                    //     }
                    // }
                    //
                    // return !suspended;
                }
            }

            return false;
        }

        private void GridPanel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }


        private void Set_Install_Path(object sender, RoutedEventArgs e)
        {
            var dlg = new FolderBrowserDialog();
            var result = dlg.ShowDialog();
            if (result.ToString() == "OK")
            {
                // Open document
                var filename = dlg.SelectedPath;

                if (!filename.EndsWith("\\"))
                {
                    filename = filename + "\\";
                }

                filename = filename + "DCS-SimpleRadio-Standalone\\";

                srPath.Text = filename;
            }
        }

        private void Set_Scripts_Path(object sender, RoutedEventArgs e)
        {
            var dlg = new FolderBrowserDialog();
            var result = dlg.ShowDialog();
            if (result.ToString() == "OK")
            {
                // Open document
                var filename = dlg.SelectedPath;

                if (!filename.EndsWith("\\"))
                {
                    filename = filename + "\\";
                }

                dcsScriptsPath.Text = filename;
            }
        }


        
        private Task<bool> UninstallSR(string srPath, string dcsScriptsPath)
        {
            try
            {
                QuitSimpleRadio(); // the servers stay, as their folder does
                Application.Current.Dispatcher.Invoke(() =>
                    {
                        InstallButton.IsEnabled = false;
                        RemoveButton.IsEnabled = false;

                        RemoveButton.Content = "Removing...";
                    }
                ); //end-invoke

                _progressBarDialog.UpdateProgress(false, $"Removing SRS");
                Logger.Info($"Removing - Paths: \nProgram:{srPath} \nDCS:{dcsScriptsPath} ");
                new Installation(_currentDirectory, Report).RemoveScripts(dcsScriptsPath);

                DeleteRegKeys();

                Installation.RemoveShortcuts();

                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error Running Uninstaller");
            }

            return Task.FromResult(false);
        }



        private async void Remove_Plugin(object sender, RoutedEventArgs e)
        {
            if (!Directory.Exists(dcsScriptsPath.Text))
            {
                dcsScriptsPath.Text = "";
                Logger.Info($"SRS Scripts path not valid - ignoring uninstall of scripts: {dcsScriptsPath.Text}");
            }
            else
            {
                if (IsDCSRunning())
                {
                    ShowDCSWarning();
                    return;
                }
            }

            _progressBarDialog = new ProgressBarDialog();
            _progressBarDialog.Owner = this;
            _progressBarDialog.Show();
            _progressBarDialog.UpdateProgress(false, Properties.Resources.MsgBoxUninstalling);

            var result = await UninstallSR(srPath.Text, dcsScriptsPath.Text);
            if (result)
            {
                _progressBarDialog.UpdateProgress(true, Properties.Resources.MsgBoxRemovedText2);
                Logger.Info($"Removed SRS Successfully!");

                MessageBox.Show(
                    Properties.Resources.MsgBoxRemovedText,
                    Properties.Resources.MsgBoxInstallTitle,
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                _progressBarDialog.UpdateProgress(true, Properties.Resources.MsgBoxUninstallError);
                MessageBox.Show(
                    Properties.Resources.MsgBoxUninstallErrorText,
                    Properties.Resources.MsgBoxInstallError,
                    MessageBoxButton.OK, MessageBoxImage.Error);

                Process.Start(new ProcessStartInfo("https://discord.gg/baw7g3t")
                    { UseShellExecute = true });

                Process.Start(new ProcessStartInfo("explorer.exe", GetWorkingDirectory())
                    { UseShellExecute = true });
            }

            Environment.Exit(0);
        }

        private void InstallScriptsCheckbox_OnChecked(object sender, RoutedEventArgs e)
        {
            dcsScriptsPath.IsEnabled = true;
        }

        private void InstallScriptsCheckbox_OnUnchecked(object sender, RoutedEventArgs e)
        {
            dcsScriptsPath.IsEnabled = false;
        }
    }
}