using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.UI;

/// <summary>
///     One thread for every test with windows. The overlays look up their styles in the application, and a process can
///     only ever have one of those.
/// </summary>
internal static class WPFThread
{
    private static readonly Lazy<Dispatcher> Dispatcher = new(Start);

    public static void Run(Action action)
    {
        Exception error = null;
        Dispatcher.Value.Invoke(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        if (error != null) throw new AggregateException(error);
    }

    /// <summary>Lets everything that is waiting for this thread happen.</summary>
    public static void Pump()
    {
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static Dispatcher Start()
    {
        var started = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                application.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/" + typeof(CurrentClient).Assembly.GetName().Name +
                                     ";component/Themes/Styles.xaml")
                });
                started.SetResult(application.Dispatcher);
                application.Run();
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