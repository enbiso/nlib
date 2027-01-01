# Enbiso NLib

[![CI](https://github.com/enbiso/nlib/actions/workflows/ci.yaml/badge.svg)](https://github.com/enbiso/nlib/actions/workflows/ci.yaml)
[![NuGet](https://img.shields.io/nuget/v/Enbiso.NLib.EventBus)](https://www.nuget.org/profiles/enbiso)

Small .NET libraries for building microservices: domain building blocks, CQRS, an event bus, idempotency and API helpers. Install only the packages you need. They target .NET 10 and .NET 11.

Upgrading from 10.x? See the [changelog](https://github.com/enbiso/nlib/blob/main/CHANGELOG.md).

## Packages

| Area | Package | What it does |
|---|---|---|
| Domain | `Enbiso.NLib.Domain` | Entities, repositories and unit of work |
| | `Enbiso.NLib.Domain.Events` | Publish domain events raised by entities |
| CQRS | `Enbiso.NLib.Cqrs` | Command bus with validation, logging and pre/post processors |
| | `Enbiso.NLib.Cqrs.Idempotent` | Command bus that returns the stored response for a repeated request ID |
| Dependency injection | `Enbiso.NLib.DependencyInjection` | Register services with attributes |
| Event bus | `Enbiso.NLib.EventBus` | Event processing and subscriptions |
| | `Enbiso.NLib.EventBus.Abstractions` | Interfaces and base types |
| | `Enbiso.NLib.EventBus.Nats` | NATS and JetStream |
| | `Enbiso.NLib.EventBus.RabbitMq` | RabbitMQ |
| | `Enbiso.NLib.EventBus.AwsSns` | AWS SNS (publish only) |
| | `Enbiso.NLib.EventInfo` | `/_events` endpoint that lists an application's events |
| Event log | `Enbiso.NLib.EventLogger` | Record published events and their state |
| | `Enbiso.NLib.EventLogger.EntityFramework` | Store the log with EF Core |
| | `Enbiso.NLib.EventLogger.Mongo` | Store the log in MongoDB |
| Idempotency | `Enbiso.NLib.Idempotency` | Track requests by ID |
| | `Enbiso.NLib.Idempotency.EntityFramework` | Store requests with EF Core |
| Web APIs | `Enbiso.NLib.GlobalExceptions` | Map exceptions to API responses |
| | `Enbiso.NLib.HttpContextService` | Read claims, route, query and JSON body values |
| | `Enbiso.NLib.OpenApi` | Swashbuckle setup and schema extension attributes |
| | `Enbiso.NLib.RestClient` | HTTP client with OAuth client credentials |

## Examples

### Commands

```csharp
public record OrderCreated(Guid Id) : ICommandResponse;

public record CreateOrder(string Customer) : ICommand<OrderCreated>;

public class CreateOrderHandler : ICommandHandler<CreateOrder, OrderCreated>
{
    public Task<OrderCreated> Handle(CreateOrder command, CancellationToken cancellationToken)
        => Task.FromResult(new OrderCreated(Guid.NewGuid()));
}

services.AddLogging(); // already there in ASP.NET Core apps
services.AddCqrs(typeof(CreateOrderHandler).Assembly);

// inject ICommandBus
var response = await commandBus.Send(new CreateOrder("Ada"));
```

To run code around every command, register an `ICommandBehavior<,>`:

```csharp
public class TimingBehavior<TCommand, TResponse> : ICommandBehavior<TCommand, TResponse>
    where TCommand : ICommand<TResponse>
    where TResponse : ICommandResponse
{
    public async Task<TResponse> Handle(TCommand command, CommandHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var response = await next();
        Console.WriteLine($"{typeof(TCommand).Name} took {Stopwatch.GetElapsedTime(started)}");
        return response;
    }
}

services.AddTransient(typeof(ICommandBehavior<,>), typeof(TimingBehavior<,>));
```

### Events

```csharp
public class OrderPlaced : Event
{
    public string Customer { get; set; }
}

public class OrderPlacedHandler : Enbiso.NLib.EventBus.EventHandler<OrderPlaced>
{
    protected override Task Handle(OrderPlaced @event) => Task.CompletedTask;
}

services.AddEventBusNats(options =>
{
    options.Servers = ["nats://localhost:4222"];
    options.Client = "billing";
    options.PublishExchange = "orders";
    options.Exchanges = ["orders"];
});
services.AddSingleton<IEventHandler, OrderPlacedHandler>();

// inject IEventSubscriptionService, and call once at startup
await subscriptions.SubscribeAll();

// inject IEventService
await events.PublishToBus(new OrderPlaced { Customer = "Ada" });
```

#### When a handler fails

A failed handler is retried. If it keeps failing, the event is moved to a dead-letter queue or stream. These are the defaults:

```csharp
services.AddEventBus(options =>
{
    options.FailureMode = EventFailureMode.DeadLetter;
    options.MaxAttempts = 3;
    options.RetryDelay = TimeSpan.FromSeconds(1); // doubles for every attempt
});
```

| Broker | Failed events go to |
|---|---|
| RabbitMQ | Queue `{Client}.dead-letter`, or `DeadLetterQueue` |
| NATS JetStream | Stream `{Client}-dead-letter`, or `DeadLetterStream` |
| Core NATS | Nowhere. They are logged and dropped |

Set `FailureMode` to `Discard` to log and drop failed events instead. Retries hold up the consumer, so keep the delays short. Only the failed handler is retried.

### Attribute-based registration

```csharp
[ScopedService(typeof(IClock))]
public class SystemClock : IClock { }

services.AddServices(typeof(SystemClock));
```

## Development

Needs the .NET SDK version in `global.json`, and the .NET 10 runtime to run the tests on both targets.

```bash
dotnet build
dotnet test   # the integration tests need Docker
```

Pull requests are built and tested by CI. To release, push a version tag that is on `main`, for example `v11.0.0`. The release workflow publishes the packages to NuGet and creates the GitHub release.

Changes are listed in [CHANGELOG.md](https://github.com/enbiso/nlib/blob/main/CHANGELOG.md).

## Licence

[GPL-3.0](https://github.com/enbiso/nlib/blob/main/LICENSE)
