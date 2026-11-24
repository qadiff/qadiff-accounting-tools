using System.Collections.Concurrent;

/// <summary>
/// Computes each key's value once. Concurrent callers share one in-flight task and later callers reuse a success.
/// A failed or canceled task is removed, so the next caller starts again instead of caching the failure.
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
        try
        {
            return await task.WaitAsync(ct);
        }
        finally
        {
            if (task.IsFaulted || task.IsCanceled)
                flights.TryRemove(KeyValuePair.Create(key, flight));
        }
    }
}
