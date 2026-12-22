using System;
using System.Threading;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Runs things on the thread it was made on. Without a user interface, on the thread that asks.</summary>
internal sealed class UIThread
{
    private readonly SynchronizationContext _context = SynchronizationContext.Current;

    /// <summary>Done when the action is.</summary>
    public Task RunAsync(Func<Task> action)
    {
        if (_context == null || _context == SynchronizationContext.Current) return action();

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _context.Post(async _ =>
        {
            try
            {
                await action();
                done.SetResult();
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }, null);
        return done.Task;
    }
}