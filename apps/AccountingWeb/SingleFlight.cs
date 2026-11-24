using System.Collections.Concurrent;

/// <summary>
/// Computes each key's value once. Concurrent callers share one in-flight task and later callers reuse a success.
/// A failed or canceled task is removed as soon as it ends, even if every caller has stopped waiting, so the next
/// caller starts again instead of receiving a cached failure.
/// The shared task must not depend on any one caller's cancellation token; a caller's token only stops its own wait.
/// </summary>
internal sealed class SingleFlight<TKey, TValue> where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, Lazy<Task<TValue>>> flights = new();

    public async Task<TValue> GetAsync(TKey key, Func<Task<TValue>> start, CancellationToken ct)
    {
        var flight = flights.GetOrAdd(key, _ => new Lazy<Task<TValue>>(start));
        Task<TValue> task;
        try
        {
            task = flight.Value;
        }
        catch
        {
            flights.TryRemove(KeyValuePair.Create(key, flight));
            throw;
        }
        if (!task.IsCompletedSuccessfully)
            _ = task.ContinueWith(ended =>
                {
                    _ = ended.Exception; // Observed here, so a failure nobody waited for is not reported as unobserved.
                    flights.TryRemove(KeyValuePair.Create(key, flight));
                }, CancellationToken.None,
                TaskContinuationOptions.NotOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        return await task.WaitAsync(ct);
    }
}
