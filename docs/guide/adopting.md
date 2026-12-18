---
description: Add Warden to a large .NET codebase without breaking the build, then turn the rules on one at a time and fix the findings with code fixes.
---

# Adopting in an existing codebase

In a new project, every Warden warning is worth fixing as it appears. In a codebase with years of history, the first
build can show hundreds, and with `TreatWarningsAsErrors` it fails. Adopt mode lets you add Warden today and fix
the findings at your own pace.

## 1. Install in adopt mode

Add the package and the switch, in `Directory.Build.props` for the whole repository:

```xml
<Project>
  <PropertyGroup>
    <WardenMode>adopt</WardenMode>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Warden.Analyzers" Version="0.*" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

Every rule is now a suggestion. The IDE shows the findings with a faint underline and in the Error List or Problems
window, and the build output stays as it was.

## 2. See what there is

Build once without adopt mode to count the findings per rule:

```shell
dotnet build -p:WardenMode= 2>&1 | grep -o "warning WRD[0-9]*" | sort | uniq -c
```

Or write a SARIF log and open it in the [SARIF viewer](https://marketplace.visualstudio.com/items?itemName=MS-SarifVSCode.sarif-viewer)
for VS Code; [CI and code scanning](./ci) shows how.

## 3. Turn the rules on one at a time

Start with the rules that matter most and have few findings, usually the security rules. In `.editorconfig`, which
wins over adopt mode:

```ini
[*.cs]
dotnet_diagnostic.WRD5001.severity = warning
dotnet_diagnostic.WRD5003.severity = warning
dotnet_diagnostic.WRD5004.severity = warning
```

Fix those findings, merge, and continue with the next rules. Once every rule is back to `warning`, remove
`WardenMode`, and new rules from later versions apply as warnings right away.

To hold the security rules to the line from the first day, add `<WardenSecurityAsErrors>true</WardenSecurityAsErrors>`
next to adopt mode. It takes precedence: every security rule fails the build, and only the performance and reliability
rules are suggestions. Use it when the security findings are few enough to fix before merging Warden.

## 4. Let the code fixes do the work

Rules with a code fix (marked on the [rules list](/rules/)) can be fixed across the solution in one command:

```shell
dotnet format analyzers --diagnostics WRD1001 WRD5008 --severity info
```

`--severity info` includes suggestions, so this works in adopt mode too. Review the diff before you commit: each fix is
only offered when the result compiles, but it is still a change to behavior. Moving a `SaveChanges` out of a loop
(WRD1004), for example, makes the loop all or nothing.

## 5. Suppress what is intended

Some findings are deliberate. Suppress them where they are, with the reason, as
[Configuration](./configuration#suppress-one-warning) shows, so the next reader knows the code was checked. For
whole folders, such as tests or generated migrations, set the rule to `none` for that path in `.editorconfig`.

## An alternative: only new code

If you upload Warden's results to GitHub code scanning ([CI and code scanning](./ci)), pull requests show only the
findings they add. Existing findings stay in the Security tab to work through, and new code is held to the rules
from the first day.
