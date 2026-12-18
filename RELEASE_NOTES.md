## 0.3.0: Thirteen new rules, a Reliability category, and code fixes

Thirteen new rules, a new Reliability category for code that compiles and passes tests but fails in production, code
fixes for nine rules, and MSBuild switches for CI and for adding Warden to an existing codebase.

### Performance
- **WRD1006**: reports a query that includes two or more collections side by side, which returns every combination
  of their rows in one SQL query. `AsSplitQuery`, `AsSingleQuery` and a configured `UseQuerySplittingBehavior` turn it
  off.
- **WRD1007**: reports rows loaded only to be deleted with `RemoveRange`, or only to have simple values assigned in a
  loop before `SaveChanges`, where `ExecuteDelete` or `ExecuteUpdate` does the same in one statement.

### Reliability
- **WRD2001**: reports `Task.WhenAll` or `Task.WhenAny` over operations on the same `DbContext`, which throws "A second
  operation was started on this context instance".
- **WRD2002**: reports a singleton or hosted service whose constructor takes a `DbContext`.
- **WRD2003**: reports a query whose condition or sort key uses a computed or `[NotMapped]` property, a method of
  your own, or a `StringComparison` overload, which EF Core cannot translate to SQL.
- **WRD2004**: reports a static `HttpClient` without `PooledConnectionLifetime`, which keeps calling the old
  address after a DNS change.
- **WRD2005**: reports `UseAuthentication` or `UseCors` added after `UseAuthorization`.

### Security
- **WRD5008**: reports a redirect to a URL from the request (open redirect).
- **WRD5009**: reports an entity bound from the request and saved as it is (over-posting).
- **WRD5010**: reports forwarded headers accepted from any client, after both known proxy lists are cleared.
- **WRD5011**: reports `RequireHttpsMetadata = false` outside a condition.
- **WRD5012**: reports an exception's message, stack trace or `ToString()` returned to the client, outside
  development.
- **WRD5013**: reports a database password written in a connection string in the code.

### Code fixes
- WRD1004 moves `SaveChanges` after the loop.
- WRD5001 turns the values in a Dapper interpolated string into parameters.
- WRD5003 and WRD5004 remove the assignment that turns the check off.
- WRD5006, WRD5007 and WRD5011 limit the setting to development, using the host environment in scope.
- WRD5008 uses `LocalRedirect`.
- WRD2004 gives the client a `SocketsHttpHandler` with `PooledConnectionLifetime`.

### Configuration
- `<WardenSecurityAsErrors>true</WardenSecurityAsErrors>` makes every security rule fail the build.
- `<WardenMode>adopt</WardenMode>` makes every rule a suggestion, so Warden can be added to a large codebase and the
  rules turned on one at a time.
- `warden.query_methods` and `warden.sql_methods` in `.editorconfig` name your own query and SQL methods, so WRD1003
  and WRD5001 cover them.

### Documentation
- New guides: adopting Warden in an existing codebase, CI and GitHub code scanning (SARIF), and how Warden compares
  with the .NET SDK, EF Core and ASP.NET Core analyzers.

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
