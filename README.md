# Warden

[![NuGet](https://img.shields.io/nuget/v/Warden.Analyzers.svg?logo=nuget)](https://www.nuget.org/packages/Warden.Analyzers)
[![NuGet downloads](https://img.shields.io/nuget/dt/Warden.Analyzers.svg)](https://www.nuget.org/packages/Warden.Analyzers)
[![CI](https://img.shields.io/github/actions/workflow/status/Mwaseemzakir/Warden/ci.yml?branch=main&label=CI)](https://github.com/Mwaseemzakir/Warden/actions/workflows/ci.yml)
[![Docs](https://img.shields.io/badge/docs-mwaseemzakir.github.io%2FWarden-4338ca.svg)](https://mwaseemzakir.github.io/Warden/)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Mwaseemzakir/Warden/blob/main/LICENSE)

**Roslyn analyzers that catch slow Entity Framework Core queries, production-only failures and security holes in .NET code, while you type.**

📖 **Documentation: [mwaseemzakir.github.io/Warden](https://mwaseemzakir.github.io/Warden/)**

Warden finds the mistakes that pass code review and only show up in production: queries that load whole tables,
N+1 queries, `SaveChanges` in loops, a `DbContext` shared between threads, queries that cannot be translated to SQL,
SQL injection, open redirects, hard-coded secrets, and security checks someone turned off to make a demo work. The warnings show in
Visual Studio, Rider and VS Code, in `dotnet build`, and in CI.

```csharp
var open = db.Orders.ToList().Where(o => o.IsOpen);
//                   ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~
// warning WRD1001: 'Where' runs in memory after 'ToList' loaded every row of the query;
//                  apply 'Where' to the query instead, so the database does the work

var open = db.Orders.Where(o => o.IsOpen).ToList();   // after the one-click fix
```

## Install

```shell
dotnet add package Warden.Analyzers
```

That's all. There is nothing to call and nothing to configure. Build your project and the warnings appear.

Warden is a development dependency: it adds nothing to your build output, and it does not flow to projects
that reference yours. It needs the .NET 8 SDK or later, or Visual Studio 2022 17.8 or later.

## Rules

### Performance

| ID | What it finds | Fix |
|---|---|---|
| [WRD1001](https://mwaseemzakir.github.io/Warden/rules/WRD1001) | `db.Orders.ToList().Where(...)`: the whole table is loaded, then filtered in memory | ✔️ |
| [WRD1002](https://mwaseemzakir.github.io/Warden/rules/WRD1002) | `db.Orders.Where(IsOpen)`: a method group or `Func` silently loads the whole table | |
| [WRD1003](https://mwaseemzakir.github.io/Warden/rules/WRD1003) | A query inside a `foreach` that runs once per item (N+1 queries) | |
| [WRD1004](https://mwaseemzakir.github.io/Warden/rules/WRD1004) | `SaveChanges` on every iteration of a loop: one round trip and one transaction per item | ✔️ |
| [WRD1005](https://mwaseemzakir.github.io/Warden/rules/WRD1005) | `using var client = new HttpClient()`: a client per request, which can run out of sockets | |
| [WRD1006](https://mwaseemzakir.github.io/Warden/rules/WRD1006) | `.Include(c => c.Orders).Include(c => c.Addresses)`: every combination of rows in one SQL query | |
| [WRD1007](https://mwaseemzakir.github.io/Warden/rules/WRD1007) | Rows loaded only to be deleted or to have a column set, where `ExecuteDelete` or `ExecuteUpdate` does it in one statement | |

### Reliability

Code that compiles and passes tests, then fails in production.

| ID | What it finds | Fix |
|---|---|---|
| [WRD2001](https://mwaseemzakir.github.io/Warden/rules/WRD2001) | `Task.WhenAll` over queries on one `DbContext`, which throws "A second operation was started" | |
| [WRD2002](https://mwaseemzakir.github.io/Warden/rules/WRD2002) | A singleton or hosted service that takes a `DbContext`, sharing one context across every request | |
| [WRD2003](https://mwaseemzakir.github.io/Warden/rules/WRD2003) | `Where(o => o.IsLarge)` on a computed property or your own method, which cannot be translated to SQL | |
| [WRD2004](https://mwaseemzakir.github.io/Warden/rules/WRD2004) | A static `HttpClient` without `PooledConnectionLifetime`, which never sees DNS changes | ✔️ |
| [WRD2005](https://mwaseemzakir.github.io/Warden/rules/WRD2005) | `UseAuthentication` or `UseCors` added after `UseAuthorization` | |

### Security

| ID | What it finds | Fix |
|---|---|---|
| [WRD5001](https://mwaseemzakir.github.io/Warden/rules/WRD5001) | SQL injection: values concatenated or interpolated into SQL for Dapper or ADO.NET | ✔️ |
| [WRD5002](https://mwaseemzakir.github.io/Warden/rules/WRD5002) | CORS that accepts any origin with credentials, so any website can act as your users | |
| [WRD5003](https://mwaseemzakir.github.io/Warden/rules/WRD5003) | JWT checks turned off: `ValidateLifetime = false`, `ValidateAudience = false` and others | ✔️ |
| [WRD5004](https://mwaseemzakir.github.io/Warden/rules/WRD5004) | TLS certificate validation turned off with `=> true` | ✔️ |
| [WRD5005](https://mwaseemzakir.github.io/Warden/rules/WRD5005) | JWT signing key written in the source code, so anyone with the code can forge tokens | |
| [WRD5006](https://mwaseemzakir.github.io/Warden/rules/WRD5006) | EF Core `EnableSensitiveDataLogging()` in every environment, which logs passwords and personal data | ✔️ |
| [WRD5007](https://mwaseemzakir.github.io/Warden/rules/WRD5007) | `UseDeveloperExceptionPage()` in every environment, which shows stack traces to anyone | ✔️ |
| [WRD5008](https://mwaseemzakir.github.io/Warden/rules/WRD5008) | `Redirect(returnUrl)` with a URL from the request: an open redirect for phishing | ✔️ |
| [WRD5009](https://mwaseemzakir.github.io/Warden/rules/WRD5009) | An entity filled from the request body saved as it is, so the client can set any column (over-posting) | |
| [WRD5010](https://mwaseemzakir.github.io/Warden/rules/WRD5010) | Forwarded headers trusted from any client, so anyone can fake their IP address | |
| [WRD5011](https://mwaseemzakir.github.io/Warden/rules/WRD5011) | `RequireHttpsMetadata = false` outside development: signing keys fetched over plain HTTP | ✔️ |
| [WRD5012](https://mwaseemzakir.github.io/Warden/rules/WRD5012) | `ex.Message`, `ex.StackTrace` or `ex.ToString()` returned to the client | |
| [WRD5013](https://mwaseemzakir.github.io/Warden/rules/WRD5013) | A database password written in a connection string in the code | |

Every rule is a warning by default.

Each rule ID links to its documentation: what it reports, why it matters, how to fix it, and when to suppress it.
The same link appears in the IDE when you click the rule ID.

Rule ID ranges:

- `WRD1xxx`: performance (LINQ, Entity Framework Core, HttpClient)
- `WRD2xxx`: reliability
- `WRD5xxx`: security

Where the .NET SDK's own analyzers cover similar ground (most of their security rules are off by default), the
[comparison](https://mwaseemzakir.github.io/Warden/guide/comparison) shows the difference.

## Configure

Change a rule's severity, or turn it off, in `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.WRD1001.severity = error

# Turn off a rule for a folder
[Migrations/**.cs]
dotnet_diagnostic.WRD1001.severity = none
```

Two MSBuild switches, in the project file or `Directory.Build.props`:

```xml
<PropertyGroup>
  <!-- Every security rule (WRD5xxx) fails the build, including rules added in later versions. -->
  <WardenSecurityAsErrors>true</WardenSecurityAsErrors>

  <!-- Adding Warden to a large codebase: every rule is a suggestion until you turn it on in .editorconfig. -->
  <WardenMode>adopt</WardenMode>
</PropertyGroup>
```

Cover your own repository and SQL helper methods too:

```ini
[*.cs]
warden.query_methods = OrderRepository.Get*
warden.sql_methods = SqlHelper.Run*
```

Generated code (files marked `<auto-generated>` or named `*.g.cs`) is never analyzed. More options, including
suppressing a single warning, are in the [configuration guide](https://mwaseemzakir.github.io/Warden/guide/configuration).
To run Warden in CI and see its findings in GitHub code scanning, see
[CI and code scanning](https://mwaseemzakir.github.io/Warden/guide/ci).

## Try it

[samples/Warden.Sample](https://github.com/Mwaseemzakir/Warden/tree/main/samples/Warden.Sample) shows every rule against the real libraries, with code that is
reported and code that is not. Open it in your IDE to see the warnings and fixes, or run it to see what the rules
protect against: it shows a flagged CORS policy letting `https://evil.example` act as the user, flagged JWT
settings accepting a token that expired an hour ago, and an admin token forged with a hard-coded signing key.

```shell
dotnet build samples/Warden.Sample   # the warnings
dotnet run --project samples/Warden.Sample   # the effects
```

## Contribute

New rules are welcome. [CONTRIBUTING.md](https://github.com/Mwaseemzakir/Warden/blob/main/CONTRIBUTING.md) explains how a rule is built, tested and documented.

## License

[MIT](https://github.com/Mwaseemzakir/Warden/blob/main/LICENSE)
