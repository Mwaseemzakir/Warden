---
description: Install the Warden.Analyzers NuGet package to find slow Entity Framework Core queries and security holes in your .NET code, in the IDE and in every build.
---

# Getting started

Warden is a set of Roslyn analyzers. It reads your code as you type and as you build, and reports code that is
slow or unsafe in ways the compiler does not catch: queries that load whole tables, N+1 queries, SQL injection,
and security checks someone turned off to make a demo work.

## Install

Add the package to each project you want checked:

```shell
dotnet add package Warden.Analyzers
```

Or in the project file:

```xml
<ItemGroup>
  <PackageReference Include="Warden.Analyzers" Version="0.*" PrivateAssets="all" />
</ItemGroup>
```

There is nothing to call and nothing to configure. Build the project and the warnings appear.

### All projects at once

To check every project in a repository, add the package once in a `Directory.Build.props` file at the root:

```xml
<Project>
  <ItemGroup>
    <PackageReference Include="Warden.Analyzers" Version="0.*" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

With central package management, put the version in `Directory.Packages.props` and use a `GlobalPackageReference`
instead:

```xml
<ItemGroup>
  <GlobalPackageReference Include="Warden.Analyzers" Version="0.2.0" />
</ItemGroup>
```

## Requirements

- The .NET 8 SDK or later, or Visual Studio 2022 17.8 or later.
- Any project type: ASP.NET Core, worker services, class libraries, console apps, Azure Functions.

Warden is a development dependency. It adds nothing to your build output, and it does not flow to projects that
reference yours.

## Where the warnings show up

- **Visual Studio, Rider and VS Code (C# Dev Kit):** squiggles as you type, with the rule ID linking to its page on
  this site. Rules with a code fix offer it in the lightbulb menu (<kbd>Ctrl</kbd>+<kbd>.</kbd>).
- **`dotnet build` and CI:** as compiler warnings, such as
  `warning WRD1003: 'First' runs a database query on every iteration of this loop`.
- **`dotnet format`:** applies the code fixes across a solution with
  `dotnet format analyzers --diagnostics WRD1001`.

## Try it on a demo project

The [sample project](https://github.com/Mwaseemzakir/Warden/tree/main/samples/Warden.Sample) shows every rule
against the real libraries (EF Core, Dapper, SqlClient, ASP.NET Core, JWT), with code that is reported and code that
is not:

```shell
git clone https://github.com/Mwaseemzakir/Warden
cd Warden
dotnet build samples/Warden.Sample          # the warnings
dotnet run --project samples/Warden.Sample  # what the rules protect against
```

The run shows a flagged CORS policy letting `https://evil.example` act as the user, flagged JWT settings accepting a
token that expired an hour ago, and a token for an admin forged with a hard-coded signing key.

## Next steps

- [Browse the rules](../rules/)
- [Change severities, fail the build, or suppress a warning](./configuration)
