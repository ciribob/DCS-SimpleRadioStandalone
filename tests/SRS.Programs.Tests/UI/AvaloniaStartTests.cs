using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Avalonia;
using SRS.Client.Desktop;
using SRS.Updates;

namespace SRS.Programs.Tests.UI;

/// <summary>What the Avalonia client asks and does when it starts.</summary>
[TestClass]
[DoNotParallelize]
public class AvaloniaStartTests
{
    [TestMethod]
    [DataRow(true, "Yes, No, Cancel", "Yes", UpdateAnswer.Install)]
    [DataRow(true, "Yes, No, Cancel", "No", UpdateAnswer.ShowPage)]
    [DataRow(true, "Yes, No, Cancel", "Cancel", UpdateAnswer.Later)]
    [DataRow(true, "Yes, No, Cancel", null, UpdateAnswer.Later)]
    [DataRow(false, "Yes, No", "Yes", UpdateAnswer.ShowPage, DisplayName = "no auto updater here")]
    [DataRow(false, "Yes, No", "No", UpdateAnswer.Later, DisplayName = "no auto updater here, no")]
    [DataRow(false, "Yes, No", null, UpdateAnswer.Later, DisplayName = "no auto updater here, closed")]
    public void AnUpdateIsOnlyInstalledWhereThatCanWork(bool canInstall, string buttons, string press, UpdateAnswer expected)
    {
        Task<UpdateAnswer> answer = null;
        AvaloniaThread.Run(() =>
        {
            var opened = new List<MessageWindow>();
            using var _ = Window.WindowOpenedEvent.AddClassHandler<MessageWindow>((window, _) => opened.Add(window));
            answer = new Dialogs().AskToUpdateAsync(new Update("stable", "page", canInstall));
            AvaloniaThread.Pump();

            var window = opened.Single();
            var all = window.GetVisualDescendants().OfType<Button>().ToList();
            Assert.AreEqual(buttons, string.Join(", ", all.Select(b => b.Content)));
            if (press == null) window.Close();
            else all.Single(b => (string)b.Content == press).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AvaloniaThread.Pump();
        });
        Assert.IsTrue(answer.Wait(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(expected, answer.Result);
    }

    [TestMethod]
    public void TheAdministratorGetsTheSameArguments()
    {
        string[] args = ["-cfg=C:\\My settings\\", "-host=1.2.3.4:5002"];
        var info = Administrator.StartInfo(@"C:\SRS\SR-ClientRadio-Avalonia.exe", args);
        Assert.AreEqual("runas", info.Verb);
        Assert.IsTrue(info.UseShellExecute, "Windows only asks with the shell");
        Assert.AreEqual(Environment.CurrentDirectory, info.WorkingDirectory);
        CollectionAssert.AreEqual(args.Append("-allowMultiple").ToArray(), info.ArgumentList);

        info = Administrator.StartInfo(@"C:\SRS\SR-ClientRadio-Avalonia.exe", ["-allowMultiple", "-host=a"]);
        CollectionAssert.AreEqual(new[] { "-host=a", "-allowMultiple" }, info.ArgumentList);
    }

    [TestMethod]
    public void AStartWithDotnetNamesTheProgram()
    {
        var info = Administrator.StartInfo(@"C:\Program Files\dotnet\dotnet.exe", ["-host=a"]);
        CollectionAssert.AreEqual(new[] { Environment.GetCommandLineArgs()[0], "-host=a", "-allowMultiple" }, info.ArgumentList);
    }

    [TestMethod]
    public void NobodyIsAskedWithoutTheSetting()
    {
        Assert.IsFalse(Administrator.IsMissing(false));
        Assert.AreEqual(!Environment.IsPrivilegedProcess, Administrator.IsMissing(true));
    }
}
