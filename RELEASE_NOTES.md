## 0.2.0: Five new rules and a documentation site

Two performance rules and three security rules, and the rule documentation now lives at
[mwaseemzakir.github.io/Warden](https://mwaseemzakir.github.io/Warden/).

### Performance
- **WRD1004**: reports Entity Framework Core `SaveChanges` or `SaveChangesAsync` on every iteration of a `foreach`
  loop, which makes one round trip and one transaction per item. Saving every N items (inside an `if`), saving
  inside a `try` in the loop, and loops over batches are not reported.
- **WRD1005**: reports an `HttpClient` created in a `using`, so it is created and disposed for each use, which can
  exhaust sockets under load. A client with `disposeHandler: false`, and a client in `Main`, are not reported.

### Security
- **WRD5005**: reports a JWT `SymmetricSecurityKey` made from a key written in the source code: a string literal or
  constant through `Encoding.GetBytes`, `Convert.FromBase64String` or `Convert.FromHexString`, a `u8` literal, or a
  byte array of constants.
- **WRD5006**: reports Entity Framework Core `EnableSensitiveDataLogging()` that is not limited to development.
- **WRD5007**: reports `UseDeveloperExceptionPage()` that is not limited to development.
- WRD5006 and WRD5007 accept any condition as a limit: an `if`, `else`, `switch`, `?:`, `#if`, an early `return`,
  or a method whose name contains `Development`, such as `Startup.ConfigureDevelopment`.

### Documentation
- Each rule's help link, shown in the IDE and in build output, now opens its page on the documentation site.

## 0.1.0: First release

Seven rules: three for Entity Framework Core and LINQ performance, four for security.

### Performance
- **WRD1001**: reports a query operator that runs in memory after an `IQueryable` was loaded with
  `ToList`, `ToArray` or `ToHashSet` (or `ToListAsync`, `ToArrayAsync`, `ToHashSetAsync`).
  Covers `Where`, `Skip`, `Take`, `Any`, `All`, `Count`, `LongCount`, `First`, `FirstOrDefault`,
  `Single`, `SingleOrDefault`, `Last`, `LastOrDefault`, `Sum`, `Min`, `Max` and `Average`.
- Code fix for WRD1001: `q.ToList().Where(p)` becomes `q.Where(p).ToList()`, and `q.ToList().Count(p)`
  becomes `q.Count(p)`. The fix is offered only when the rewritten code compiles and the
  operator then runs in the query, checked separately for each fix, so applying several fixes in a row stays safe.
- **WRD1002**: reports a LINQ operator on an `IQueryable` given a method group or a `Func`, which makes it bind to
  `Enumerable` and load the whole query into memory.
- **WRD1003**: reports a query inside a `foreach` loop that uses the loop variable, so it runs once per item (N+1).

### Security
- **WRD5001**: reports SQL for Dapper or ADO.NET built by concatenating or interpolating values (SQL injection).
  Numbers, dates, GUIDs, enums and constants are not reported.
- **WRD5002**: reports a CORS policy that accepts any origin through `SetIsOriginAllowed(_ => true)` and also
  calls `AllowCredentials()`.
- **WRD5003**: reports `TokenValidationParameters` checks set to `false`: `ValidateIssuer`, `ValidateAudience`,
  `ValidateLifetime`, `RequireExpirationTime` and `RequireSignedTokens`.
- **WRD5004**: reports a certificate validation callback that always returns `true`, or
  `DangerousAcceptAnyServerCertificateValidator`.
