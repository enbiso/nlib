# Changelog

All packages share one version number. Releases before 10.1.0 are listed on [GitHub](https://github.com/enbiso/nlib/releases).

## 11.0.0

Targets .NET 10 and .NET 11.

### Upgrading from 10.x

Most applications only need to recompile. Check these points:

- **MediatR is gone.** `ICommand`, `ICommandHandler`, `ICommandBus`, `IDomainEvent` and `IDomainEventHandler` keep the same methods. If you used MediatR's own types through NLib:

  | Before | Now |
  |---|---|
  | `IMediator.Send` | `ICommandBus.Send` |
  | `IMediator.Publish` | `IDomainEventBus.Publish` |
  | `IPipelineBehavior<,>` | `ICommandBehavior<,>`, with `CommandHandlerDelegate<>` for `next` |

  To keep using MediatR for other things, reference and register it yourself.
- **Failed events are kept.** `FailureMode` is now `DeadLetter`: handlers are retried, then the event goes to a dead-letter queue or stream. Watch those, or set `FailureMode` to `Discard` for the old behaviour. The application needs permission to create the queue or stream.
- **RabbitMQ:** `IRabbitMqConnection.CreateModel` and `VerifyConnection` are replaced by `CreateChannelAsync`, because RabbitMQ.Client 7 is async only.
- **NATS:** the deprecated `NATS.Client` is replaced by `NATS.Net`. `INatsConnection`, `IJetStreamConnection` and `NatsPolicyBuilder` are replaced by `NatsEventBusConnection`, which exposes the NATS and JetStream clients. `NatsOptions.RetryCount` is removed, because the client keeps reconnecting.
- **Idempotency:** `IRequestManager` and `IRequestLogRepo` have new methods. This matters only if you call or implement them yourself. The table is unchanged. Send idempotent commands outside a database transaction, so that other requests can see the claim.
- **OpenAPI:** Swashbuckle 11 uses Microsoft.OpenApi 3. `ExtAttribute.Value` is now a `JsonNode`, so custom attributes derived from `ExtAttribute` need a small change.
- **`IdentityServer.Mongo` is discontinued.** 10.2 is its last version line.

### Fixed

- Overlapping requests with the same ID no longer run an idempotent command twice. The second one gets a `RequestInProgressException`, or the stored response if the first has finished.
- `AddCqrs` and `AddDomainEvents` can be called more than once, and with different assemblies. Before, only the first call's handlers were registered.
- RabbitMQ and JetStream publishing waits for the broker to confirm the event.
- The RabbitMQ consumer comes back after its queue or channel is lost, and the JetStream consumer after its stream is lost.
- Schema extensions are written for properties renamed with `JsonPropertyName`.

### Added

- `ICommandBehavior<,>` to wrap command handling.
- `EventBusOptions.MaxConcurrency` to process several events at the same time.
- `IdempotencyOptions.InProgressTimeout`, after which a crashed request can be sent again.

## 10.2.0

### Security

- `IdentityServer.Mongo`: revoking grants now works. Filters treated every value that wasn't set as "must be empty", so calls such as "remove all grants of this user and client" deleted nothing. **If you use this package, update it, then revoke the grants that should already have been removed.**

### Fixed

- `EventLogger.Mongo`: storing an event failed with a `GuidSerializer` error in 10.0.0 and 10.1.0. IDs are now written in the standard format, and the legacy format is still readable.
- `EventLogger`: the log now stores the whole event. Before, it kept only the event's ID and date.
- `EventBus`: a received `Event` keeps the ID and date it was published with.
- `EventBus`: a malformed message no longer ends the process.
- `EventBus.RabbitMq`: publishing no longer leaves a channel open for every event.
- `EventBus.RabbitMq`: subscribing works on a new broker where the queue doesn't exist yet, and the consumer restarts if its channel fails.
- `EventBus.RabbitMq`: `AddEventBusRabbitMq` registers the event bus itself, like the other brokers. Calling `AddEventBus` as well is harmless.
- `EventBus.Nats`: JetStream publishing reports errors instead of losing them, a failed poll no longer stops the subscription, and disposing no longer opens a new connection.
- `RestClient`: thread-safe. Concurrent calls share one token, and DNS changes are picked up.
- `HttpContextService`: returns `null` outside a request instead of failing.

### Added

- `EventBusOptions.FailureMode`. With `DeadLetter`, failed handlers are retried and the event is then moved to a dead-letter queue (RabbitMQ) or stream (JetStream). The default is still `Discard`, and changes to `DeadLetter` in 11.0.0.

### Deprecated

- `IdentityServer.Mongo`: 10.2 is the last version line. It isn't part of 11.0.0.

## 10.1.0

### Security

- Updated `MongoDB.Driver` and the Microsoft packages to versions without known vulnerabilities, and removed the vulnerable `System.Text.Json` package reference. .NET 10 already includes it.

### Changed

- MediatR is pinned to 12.5.0, the last version under the Apache-2.0 licence. If your application references MediatR 13 or later itself, NuGet keeps using your version.
- Updated `AWSSDK.SimpleNotificationService` to 4.1 and `NATS.Client` to 1.1.8.
- Packages now declare their licence (GPL-3.0) and include a README, XML docs and symbols.
- Assembly versions now match the package version.
