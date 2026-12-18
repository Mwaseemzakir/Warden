---
description: Run Warden in CI, fail the build on security findings, and upload the results to GitHub code scanning as SARIF so pull requests show new findings inline.
---

# CI and code scanning

Warden runs inside the compiler, so every `dotnet build` in CI already runs it. Nothing needs installing on the build
agent.

## Fail the build on security findings

In `Directory.Build.props`:

```xml
<PropertyGroup>
  <WardenSecurityAsErrors>true</WardenSecurityAsErrors>
</PropertyGroup>
```

A pull request that adds SQL injection, an open redirect or a disabled certificate check then fails CI. The other
rules stay warnings. To fail on every warning, use `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, or
`dotnet build -warnaserror` in CI only.

## GitHub code scanning

Code scanning shows each finding as an alert in the repository's Security tab, and as an annotation on the lines a
pull request changes. Only the findings a pull request adds are shown on it, which makes it a good way to hold new
code to the rules while the old findings are worked through.

The compiler writes its findings to a SARIF log when `ErrorLog` is set. Add this to `Directory.Build.props` at the
root of the repository, so every project writes its own file:

```xml
<PropertyGroup Condition="'$(WardenSarif)' == 'true'">
  <ErrorLog>$(MSBuildThisFileDirectory)artifacts/sarif/$(MSBuildProjectName).sarif,version=2.1</ErrorLog>
</PropertyGroup>
```

Then, in a workflow:

```yaml
name: Code scanning

on:
  push:
    branches: [main]
  pull_request:

permissions:
  contents: read
  security-events: write   # upload results to code scanning

jobs:
  warden:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7

      - uses: actions/setup-dotnet@v6
        with:
          dotnet-version: 10.0.x

      # The compiler does not create the folder for the log.
      - run: mkdir -p artifacts/sarif

      - run: dotnet build -p:WardenSarif=true

      # Each project writes its own log, with every compiler warning. Code scanning rejects several uploads from the
      # same tool, so keep the Warden results and put them in one file.
      - name: Merge Warden results
        run: |
          jq -s '
            [ .[].runs[] ] as $runs
            | {
                "$schema": "https://json.schemastore.org/sarif-2.1.0.json",
                version: "2.1.0",
                runs: [ {
                  tool: { driver: {
                    name: "Warden",
                    informationUri: "https://mwaseemzakir.github.io/Warden/",
                    rules: ([ $runs[].tool.driver.rules[]? | select(.id | startswith("WRD")) ] | unique_by(.id))
                  } },
                  results: [ $runs[].results[]? | select(.ruleId | startswith("WRD")) | del(.ruleIndex) ]
                } ]
              }' artifacts/sarif/*.sarif > warden.sarif

      - uses: github/codeql-action/upload-sarif@v4
        with:
          sarif_file: warden.sarif
          category: warden
```

Code scanning is free for public repositories. Private repositories need GitHub Code Security (formerly part of
GitHub Advanced Security).

### Notes

- The compiler writes the log, so a project that is not recompiled because nothing changed keeps its old log. CI
  builds from a clean checkout, so this only matters locally.
- `version=2.1` matters: the compiler's default SARIF version is 1.0, which code scanning does not accept.
- Each rule in the results links to its page on this site, which code scanning shows next to the alert.

## Azure DevOps and other systems

Any system that reads compiler warnings from the build log shows Warden's findings with no extra setup. For a
report, publish the `artifacts/sarif` folder as a build artifact: Azure DevOps displays it with the
[SARIF SAST Scans Tab](https://marketplace.visualstudio.com/items?itemName=sariftools.scans) extension.
