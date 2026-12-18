---
description: How Warden's rules relate to the .NET SDK's CA rules, Entity Framework Core's analyzers and the ASP.NET Core ASP rules, and what each one reports that the others do not.
---

# Compared with built-in analyzers

The .NET SDK, Entity Framework Core and ASP.NET Core ship analyzers of their own. Warden adds a rule only when none of
them reports the problem by default, and keeps its rules quiet where one of them already covers the code.

In short:

- Most of the SDK's security rules (`CA2100`, `CA3xxx`, `CA53xx`, `CA54xx`) are **off by default**. Many projects
  never turn them on, and some of them run a data flow analysis that is slow on large solutions. Warden's rules are
  on by default and look at one method at a time.
- Several problems Warden reports are only caught **at run time** otherwise: an exception the first time the code
  runs against a real database, a warning in a log, or a startup check that is on only in development.
- Nothing built in reports the **performance** problems in the `WRD1xxx` range.

## Rule by rule

| Warden rule | Closest built-in check | Difference |
|---|---|---|
| [WRD1001](/rules/WRD1001) Query operator after materialization | None | |
| [WRD1002](/rules/WRD1002) Delegate passed to IQueryable | None | |
| [WRD1003](/rules/WRD1003) Query in a loop | None | |
| [WRD1004](/rules/WRD1004) SaveChanges in a loop | None | |
| [WRD1005](/rules/WRD1005) HttpClient created per use | None | |
| [WRD1006](/rules/WRD1006) Several collections included | EF Core's `MultipleCollectionIncludeWarning` | A log entry at run time, each time the query runs |
| [WRD1007](/rules/WRD1007) Loaded to update or delete | None | |
| [WRD2001](/rules/WRD2001) DbContext used concurrently | EF Core's `InvalidOperationException` | Thrown at run time, often only under load |
| [WRD2002](/rules/WRD2002) Singleton takes a DbContext | Dependency injection scope validation | At startup, and on by default only in development |
| [WRD2003](/rules/WRD2003) Member not translatable to SQL | EF Core's "could not be translated" exception | Thrown at run time, not by the in-memory provider used in tests |
| [WRD2004](/rules/WRD2004) Static HttpClient ignores DNS | None | |
| [WRD2005](/rules/WRD2005) Middleware order | [ASP0001](https://learn.microsoft.com/aspnet/core/diagnostics/asp0001) | ASP0001 checks `UseAuthorization` against `UseRouting`, not authentication or CORS |
| [WRD5001](/rules/WRD5001) SQL built from strings | [CA2100](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca2100), [CA3001](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca3001), EF1002 | CA rules are off by default and do not know Dapper; EF1002 covers EF Core's raw SQL methods only |
| [WRD5002](/rules/WRD5002) CORS any origin with credentials | ASP.NET Core's check for `AllowAnyOrigin` | The run-time check does not catch `SetIsOriginAllowed(_ => true)` |
| [WRD5003](/rules/WRD5003) Token validation disabled | [CA5404](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca5404), [CA5405](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca5405) | Off by default; no code fix |
| [WRD5004](/rules/WRD5004) Certificate validation disabled | [CA5359](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca5359) | Off by default, and covers only `ServicePointManager`, which `HttpClient` does not use on .NET Core |
| [WRD5005](/rules/WRD5005) Hard-coded signing key | Secret scanning in your Git host | Runs after the code is pushed; a random key string has no pattern to recognize |
| [WRD5006](/rules/WRD5006) Sensitive data logging | None | |
| [WRD5007](/rules/WRD5007) Developer exception page | None | |
| [WRD5008](/rules/WRD5008) Open redirect | [CA3007](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca3007) | Off by default; follows values further, at a cost |
| [WRD5009](/rules/WRD5009) Entity bound from the request | None | |
| [WRD5010](/rules/WRD5010) Forwarded headers from anyone | None | |
| [WRD5011](/rules/WRD5011) HTTPS metadata not required | None | |
| [WRD5012](/rules/WRD5012) Exception details returned | [CA3004](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca3004) | Off by default |
| [WRD5013](/rules/WRD5013) Connection string password | Secret scanning in your Git host | Runs after the code is pushed, when the password is already in the history |

## Using both

Warden and the built-in rules can run together. Where two report the same line (WRD5003 and CA5404, for example),
turn one of them off in `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.CA5404.severity = none
```

To turn on the SDK's security rules as well, set `<AnalysisModeSecurity>All</AnalysisModeSecurity>` in the project
file. Expect more findings to review: the data flow rules report any value that might come from the request.
