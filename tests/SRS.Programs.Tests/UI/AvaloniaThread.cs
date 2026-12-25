using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using SRS.Client.Avalonia;

namespace SRS.Programs.Tests.UI;

/// <summary>One thread for every test with Avalonia windows: a process can only have one Avalonia application.</summary>
internal static class AvaloniaThread
{
    private static readonly Lazy<bool> Started = new(Start);

    public static void Run(Action action)
    {
        _ = Started.Value;
        Dispatcher.UIThread.Invoke(action);
    }

    /// <summary>Lets everything that is waiting for this thread happen.</summary>
    public static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
    }

    private static bool Start()
    {
        var started = new TaskCompletionSource<bool>();
        var thread = new Thread(() =>
        {
            try
            {
                AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
                started.SetResult(true);
                Dispatcher.UIThread.MainLoop(CancellationToken.None);
            }
            catch (Exception ex)
            {
                started.TrySetException(ex);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.GetAwaiter().GetResult();
    }
}
