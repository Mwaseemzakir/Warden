---
layout: home
title: Warden, Roslyn analyzers for EF Core performance and .NET security
titleTemplate: false
description: Free Roslyn analyzers for .NET that find slow Entity Framework Core queries, N+1 queries, DbContext misuse, SQL injection, open redirects, hard-coded secrets and disabled security checks while you type.

hero:
  name: Warden
  text: Catch slow EF Core queries and security holes while you type
  tagline: Roslyn analyzers for .NET that find the mistakes that pass code review and only show up in production. One NuGet package, nothing to configure.
  image:
    src: /logo.svg
    alt: Warden shield logo
  actions:
    - theme: brand
      text: Get started
      link: /guide/getting-started
    - theme: alt
      text: Browse the rules
      link: /rules/
    - theme: alt
      text: View on GitHub
      link: https://github.com/Mwaseemzakir/Warden

features:
  - title: Entity Framework Core performance
    details: Queries that load whole tables into memory, N+1 queries in loops, SaveChanges on every iteration, cartesian explosion from several includes, and rows loaded only to be deleted.
    link: /rules/#performance
    linkText: Performance rules
  - title: Failures that only show in production
    details: A DbContext shared between threads or held by a singleton, LINQ that cannot be translated to SQL, a static HttpClient that never sees DNS changes, and middleware in the wrong order.
    link: /rules/#reliability
    linkText: Reliability rules
  - title: ASP.NET Core security
    details: SQL injection in Dapper and ADO.NET, open redirects, over-posting, CORS open to every website, JWT checks turned off, hard-coded keys and passwords, and TLS validation disabled.
    link: /rules/#security
    linkText: Security rules
  - title: In the IDE and in CI
    details: Warnings appear in Visual Studio, Rider and VS Code as you type, in dotnet build, and in GitHub code scanning, so a pull request cannot slip them through.
    link: /guide/ci
    linkText: CI and code scanning
  - title: Few false positives
    details: Every rule is tested against the real libraries, and against the code it must not report. A warning from Warden is worth reading.
---

## Install

```shell
dotnet add package Warden.Analyzers
```

That's all. Build your project and the warnings appear. Warden is a development dependency: it adds nothing to your
build output and does not flow to projects that reference yours.

## What it looks like

```csharp
var open = db.Orders.ToList().Where(o => o.IsOpen);
//                   ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~
// warning WRD1001: 'Where' runs in memory after 'ToList' loaded every row of the query;
//                  apply 'Where' to the query instead, so the database does the work

var open = db.Orders.Where(o => o.IsOpen).ToList();   // after the one-click fix
```

```csharp
IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("my-super-secret-key"));
//                 ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~
// warning WRD5005: The key that signs tokens is written in the source code, so anyone who
//                  can read the code can create valid tokens for any user
```

See [all rules](./rules/), [configure](./guide/configuration) their severity, or [add Warden to an existing
codebase](./guide/adopting) one rule at a time.
