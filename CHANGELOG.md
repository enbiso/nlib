# Changelog

All packages share one version number. Releases before 10.1.0 are listed on [GitHub](https://github.com/enbiso/nlib/releases).

## 10.1.0

### Security

- Updated `MongoDB.Driver` and the Microsoft packages to versions without known vulnerabilities, and removed the vulnerable `System.Text.Json` package reference. .NET 10 already includes it.

### Changed

- MediatR is pinned to 12.5.0, the last version under the Apache-2.0 licence. If your application references MediatR 13 or later itself, NuGet keeps using your version.
- Updated `AWSSDK.SimpleNotificationService` to 4.1 and `NATS.Client` to 1.1.8.
- Packages now declare their licence (GPL-3.0) and include a README, XML docs and symbols.
- Assembly versions now match the package version.
