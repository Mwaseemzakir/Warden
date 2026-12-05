# Contributing to Warden

## Build and test

```shell
dotnet build Warden.sln
dotnet test Warden.sln
```

The repository uses the SDK pinned in `global.json` and sets every package version once, in
`Directory.Packages.props`.

## Repository layout

| Path | What it is |
|---|---|
| `src/Warden` | The analyzers. Compilers load this assembly, so it targets `netstandard2.0` and must not reference `Microsoft.CodeAnalysis.Workspaces`. |
| `src/Warden.CodeFixes` | The lightbulb fixes. Only IDEs and `dotnet format` load this assembly. |
| `src/Warden.Analyzers` | The NuGet package. No code: it packs both assemblies into `analyzers/dotnet/cs`. |
| `tests/Warden.Analyzers.Tests` | Analyzer and code fix tests. |
| `samples/Warden.Sample` | A demo of every rule against the real libraries (EF Core, Dapper, SqlClient, ASP.NET Core, JWT). |
| `docs` | The documentation site (VitePress), deployed to [mwaseemzakir.github.io/Warden](https://mwaseemzakir.github.io/Warden/). |
| `docs/rules` | One page per rule. Each diagnostic's help link opens the page's address on the site. |

## Adding a rule

Every rule needs all of these. A pull request missing one is not ready.

1. **An ID** in [`DiagnosticIds.cs`](src/Warden/DiagnosticIds.cs), the next free number in its range:
   `WRD1xxx` for performance, `WRD5xxx` for security. IDs are never reused or renumbered.
2. **A descriptor** in [`DiagnosticDescriptors.cs`](src/Warden/DiagnosticDescriptors.cs). The message says what
   is wrong and what to do instead, in one sentence.
3. **The analyzer**, in a folder for its area (`Linq/`, `EntityFrameworkCore/`, `Http/`, `Security/`). Seal it, call
   `EnableConcurrentExecution` and `ConfigureGeneratedCodeAnalysis(None)`, and resolve the types it needs once,
   in `RegisterCompilationStartAction`. Prefer operation actions (`IOperation`) to syntax actions.
4. **A code fix**, if one is safe, in the same folder under `src/Warden.CodeFixes`. Offer it only when the result
   is correct. A fix that compiles but changes behavior is worse than no fix.
5. **Tests** covering what is reported, what is fixed, and, just as important, what is **not** reported.
   A false positive costs more users than a missed bug.
6. **A row** in [`AnalyzerReleases.Unshipped.md`](src/Warden/AnalyzerReleases.Unshipped.md). The build fails without it.
7. **A page** in `docs/rules/WRD####.md`, a row in the README's rules table, and a line in `RELEASE_NOTES.md`.
   The page starts with `# WRD####: <descriptor title>` and has the same sections as the others; its first
   paragraph under `## Cause` becomes the page's description in search results. The site's sidebar and rules table
   pick the page up by themselves. README links use the site's full URL, since nuget.org shows the README.
8. **A demo file** in `samples/Warden.Sample`, with "Reported" and "Not reported" examples that use the real
   library. End each line that must get the warning with `// expect: WRD####`, or `// expect: WRD#### (no fix)`
   when the code fix must not be offered.

`RuleCatalogTests` and `SampleTests` fail when a rule is missing its doc page, README row, release tracking row or
demo example.

## How the demo is tested

The unit tests use small stubs of EF Core, Dapper and ASP.NET Core, so they do not download packages. A stub with
the wrong namespace or parameter name would let a rule pass its tests and never fire in real code. `SampleTests`
closes that gap: it compiles the demo against the real libraries and fails when

- a line marked `// expect:` does not get its warning, or any other line gets one;
- the demo does not compile;
- applying the WRD1001 fix to the whole demo leaves code that does not compile, fixes a case marked `(no fix)`,
  or leaves a fixable case behind.

Run the demo to see the effect of each rule: `dotnet run --project samples/Warden.Sample`.

## Documentation site

The site is built with [VitePress](https://vitepress.dev) from the Markdown in `docs`. To preview it:

```shell
cd docs
npm ci
npm run dev
```

`npm run build` fails on a dead link; CI runs it on every pull request.

## Releasing

1. Move the rules in `AnalyzerReleases.Unshipped.md` to `AnalyzerReleases.Shipped.md` under `## Release x.y.z`.
2. Update `RELEASE_NOTES.md`. It becomes the release notes on nuget.org.
3. Raise `<Version>` in `Directory.Build.props` when the major or minor version changes.
4. Merge into `production`. Only the `production` branch publishes:
   - `nuget-publish.yml` builds, tests and pushes `Warden.Analyzers` to nuget.org and GitHub Packages as
     `MAJOR.MINOR.<run number>`, then tags the commit `v<version>` and creates a GitHub release with the notes.
     A push that only changes `docs/` publishes no package.
   - `docs.yml` deploys the documentation site, so the help links in the new package open live pages.

Publishing needs the `NUGET_API_KEY` repository secret: a nuget.org API key with push rights for `Warden.Analyzers`.
