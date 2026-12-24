using System;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using Windows.Foundation;

// Adapt the per-namespace WinMD files included with Windows, without an SDK.
static class WinTasks
{
    public static TaskAwaiter<T> GetAwaiter<T>(this IAsyncOperation<T> op)
    {
        var task = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        op.Completed = (sender, state) => {
            try { task.TrySetResult(sender.GetResults()); }
            catch(Exception e) { task.TrySetException(e); }
        };
        return task.Task.GetAwaiter();
    }
    public static TaskAwaiter<bool> GetAwaiter<T>(this IAsyncActionWithProgress<T> op)
    {
        var task = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        op.Completed = (sender, state) => {
            try { sender.GetResults(); task.TrySetResult(true); }
            catch(Exception e) { task.TrySetException(e); }
        };
        return task.Task.GetAwaiter();
    }
}
