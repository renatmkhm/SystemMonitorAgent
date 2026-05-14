using System.Collections.Concurrent;
using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Retry;

public sealed class BoundedRetryQueue
{
    private readonly ConcurrentQueue<MonitorPayload> _items = new();
    private readonly int _capacity;
    private int _count;

    public BoundedRetryQueue(int capacity)
    {
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least 1.");
        }

        _capacity = capacity;
    }

    public int Count => Volatile.Read(ref _count);

    public bool TryEnqueue(MonitorPayload payload)
    {
        while (true)
        {
            var current = Volatile.Read(ref _count);
            if (current >= _capacity)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _count, current + 1, current) == current)
            {
                _items.Enqueue(payload);
                return true;
            }
        }
    }

    public bool TryDequeue(out MonitorPayload? payload)
    {
        if (!_items.TryDequeue(out payload))
        {
            payload = null;
            return false;
        }

        Interlocked.Decrement(ref _count);
        return true;
    }
}
