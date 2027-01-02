using System.Collections.Concurrent;

namespace BudgetBoard.Service.Helpers;

public static class NetWorthWidgetConfigurationLock
{
    internal sealed class LockEntry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        /// <summary>
        /// The requests holding or waiting for the lock. Only read or changed while synchronized on
        /// <see cref="Locks"/>.
        /// </summary>
        public int Users;
    }

    private static readonly Dictionary<Guid, LockEntry> Locks = [];

    public static async Task<DisposableLock> AcquireLockAsync(Guid widgetSettingsId)
    {
        LockEntry? lockEntry;

        // Finding the entry and counting this request happen together, so the entry cannot be
        // removed in between.
        lock (Locks)
        {
            if (!Locks.TryGetValue(widgetSettingsId, out lockEntry))
            {
                lockEntry = new LockEntry();
                Locks.Add(widgetSettingsId, lockEntry);
            }

            lockEntry.Users++;
        }

        await lockEntry.Semaphore.WaitAsync();
        return new DisposableLock(widgetSettingsId, lockEntry);
    }

    private static void Release(Guid widgetSettingsId, LockEntry lockEntry)
    {
        lockEntry.Semaphore.Release();

        lock (Locks)
        {
            if (--lockEntry.Users == 0)
            {
                Locks.Remove(widgetSettingsId);
                lockEntry.Semaphore.Dispose();
            }
        }
    }

    public sealed class DisposableLock : IDisposable
    {
        private readonly Guid _widgetSettingsId;
        private readonly LockEntry _lockEntry;
        private bool _disposed;

        internal DisposableLock(Guid widgetSettingsId, LockEntry lockEntry)
        {
            _widgetSettingsId = widgetSettingsId;
            _lockEntry = lockEntry;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Release(_widgetSettingsId, _lockEntry);
        }
    }
}
