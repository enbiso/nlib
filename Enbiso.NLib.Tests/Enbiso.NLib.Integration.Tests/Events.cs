using System.Collections.Concurrent;
using Enbiso.NLib.EventBus;

namespace Enbiso.NLib.Integration.Tests;

public class OrderPlaced : Event
{
    public string Customer { get; set; }
}

public class OrderPlacedHandler : Enbiso.NLib.EventBus.EventHandler<OrderPlaced>
{
    private readonly ConcurrentDictionary<string, TaskCompletionSource<OrderPlaced>> _received = new();

    /// <summary>
    /// Customers whose events fail
    /// </summary>
    public const string Failing = "failing";

    public Task<OrderPlaced> Received(string customer) =>
        Source(customer).Task.WaitAsync(TimeSpan.FromSeconds(30));

    protected override Task Handle(OrderPlaced @event)
    {
        if (@event.Customer == Failing) throw new InvalidOperationException("Handler failed");
        Source(@event.Customer).TrySetResult(@event);
        return Task.CompletedTask;
    }

    private TaskCompletionSource<OrderPlaced> Source(string customer) => _received.GetOrAdd(customer,
        _ => new TaskCompletionSource<OrderPlaced>(TaskCreationOptions.RunContinuationsAsynchronously));
}

public static class Wait
{
    public static async Task<T> For<T>(Func<T> get) where T : class
    {
        for (var i = 0; i < 100; i++)
        {
            if (get() is { } value) return value;
            await Task.Delay(200);
        }
        throw new TimeoutException();
    }
}
