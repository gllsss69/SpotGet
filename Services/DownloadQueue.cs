using System.Threading;

namespace SpotGet.Services;

/// <summary>
/// Обмежує кількість одночасних завантажень з YouTube.
/// Якщо ліміт досягнуто, нові запити чекають у черзі.
/// </summary>
public class DownloadQueue
{
    private readonly SemaphoreSlim _semaphore;
    private const int MaxQueuedWaiters = 32;
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(60);
    private int _waiters;

    public DownloadQueue(int maxConcurrent = 3)
    {
        _semaphore = new SemaphoreSlim(maxConcurrent, maxConcurrent);
    }

    public int AvailableSlots => _semaphore.CurrentCount;

    /// <summary>
    /// Виконує задачу завантаження в рамках обмеження.
    /// Якщо всі слоти зайняті, запит чекає своєї черги.
    /// </summary>
    public async Task<T> EnqueueAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default)
    {
        var waiters = Interlocked.Increment(ref _waiters);
        if (waiters > MaxQueuedWaiters)
        {
            Interlocked.Decrement(ref _waiters);
            throw new InvalidOperationException("Черга завантажень переповнена. Спробуйте пізніше.");
        }

        using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        waitCts.CancelAfter(MaxWait);
        try
        {
            await _semaphore.WaitAsync(waitCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("Черга завантажень зайнята. Спробуйте пізніше.");
        }
        finally
        {
            Interlocked.Decrement(ref _waiters);
        }

        try
        {
            return await work(ct);
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
