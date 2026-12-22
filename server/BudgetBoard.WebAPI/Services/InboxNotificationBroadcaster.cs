using System.Threading.Channels;

namespace BudgetBoard.WebAPI.Services;

public sealed class InboxNotificationBroadcaster
{
    private const int MaxConnections = 256;
    private const int MaxConnectionsPerUser = 8;
    private readonly object gate = new();
    private readonly Dictionary<Guid, HashSet<Subscription>> subscriptions = [];
    private int connectionCount;

    public Subscription? Subscribe(Guid userId)
    {
        lock (gate)
        {
            if (connectionCount >= MaxConnections)
            {
                return null;
            }

            if (!subscriptions.TryGetValue(userId, out var userSubscriptions))
            {
                userSubscriptions = [];
                subscriptions.Add(userId, userSubscriptions);
            }

            if (userSubscriptions.Count >= MaxConnectionsPerUser)
            {
                return null;
            }

            var subscription = new Subscription(this, userId);
            userSubscriptions.Add(subscription);
            connectionCount++;
            return subscription;
        }
    }

    public void Publish(Guid userId)
    {
        lock (gate)
        {
            if (subscriptions.TryGetValue(userId, out var userSubscriptions))
            {
                foreach (var subscription in userSubscriptions)
                {
                    subscription.Notify();
                }
            }
        }
    }

    private void Remove(Subscription subscription, Guid userId)
    {
        lock (gate)
        {
            if (
                subscriptions.TryGetValue(userId, out var userSubscriptions)
                && userSubscriptions.Remove(subscription)
            )
            {
                connectionCount--;
                if (userSubscriptions.Count == 0)
                {
                    subscriptions.Remove(userId);
                }
            }
        }
    }

    public sealed class Subscription : IDisposable
    {
        private readonly InboxNotificationBroadcaster owner;
        private readonly Guid userId;
        private readonly Channel<bool> channel = Channel.CreateBounded<bool>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite }
        );
        private Task<bool>? pendingRead;

        internal Subscription(InboxNotificationBroadcaster owner, Guid userId)
        {
            this.owner = owner;
            this.userId = userId;
        }

        internal void Notify() => channel.Writer.TryWrite(true);

        public async Task WaitAsync(CancellationToken cancellationToken) =>
            await channel.Reader.ReadAsync(cancellationToken);

        public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            pendingRead ??= channel.Reader.WaitToReadAsync().AsTask();
            var timeoutOrCancellation = Task.Delay(timeout, cancellationToken);
            if (await Task.WhenAny(pendingRead, timeoutOrCancellation) != pendingRead)
            {
                return false;
            }

            if (!await pendingRead)
            {
                return false;
            }

            pendingRead = null;
            return channel.Reader.TryRead(out _);
        }

        public void Dispose()
        {
            owner.Remove(this, userId);
            channel.Writer.TryComplete();
        }
    }
}
