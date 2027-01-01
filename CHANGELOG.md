# Changelog

All packages share one version number. Releases before 10.1.0 are listed on [GitHub](https://github.com/enbiso/nlib/releases).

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
