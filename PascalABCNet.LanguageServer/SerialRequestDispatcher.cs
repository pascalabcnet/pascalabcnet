namespace PascalABCNet.LanguageServer;

internal sealed class SerialRequestDispatcher
{
    private readonly object _syncRoot = new();
    private Task _tail = Task.CompletedTask;

    public bool IsBusy
    {
        get { lock (_syncRoot) return !_tail.IsCompleted; }
    }

    public Task RunAsync(Func<Task> action, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            await action().ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        Task<T> scheduled;

        lock (_syncRoot)
        {
            scheduled = RunAfterAsync(_tail, action, cancellationToken);
            _tail = scheduled.ContinueWith(
                _ => { },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        // The RPC can finish immediately on cancellation. Keep the actual task
        // in the chain so later work still waits for the running predecessor.
        return cancellationToken.CanBeCanceled ? scheduled.WaitAsync(cancellationToken) : scheduled;
    }

    private static async Task<T> RunAfterAsync<T>(
        Task predecessor,
        Func<Task<T>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            // Even an empty queue must release the RPC caller before synchronous analysis starts.
            await predecessor.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }
        catch
        {
            // A failed request must not stop later LSP messages from being processed.
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await action().ConfigureAwait(false);
    }
}
