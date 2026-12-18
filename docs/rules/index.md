---
title: All rules
description: Every Warden rule for .NET, with what it finds and how to fix it. Entity Framework Core and LINQ performance (WRD1xxx), reliability (WRD2xxx) and ASP.NET Core security (WRD5xxx).
---

<script setup>
import { data as rules } from './rules.data'

const performance = rules.filter((rule) => rule.category === 'Performance')
const reliability = rules.filter((rule) => rule.category === 'Reliability')
const security = rules.filter((rule) => rule.category === 'Security')
</script>

# All rules

Every rule is a warning by default and can be changed or turned off in `.editorconfig`, as
[Configuration](../guide/configuration) shows. Each rule's page explains what it reports, why it matters, how to fix
it, when to suppress it, and what it deliberately does not report.

Rule ID ranges:

- `WRD1xxx`: performance (LINQ, Entity Framework Core, HttpClient)
- `WRD2xxx`: reliability: code that compiles and passes tests but fails in production
- `WRD5xxx`: security

## Performance

<table>
  <thead>
    <tr><th>ID</th><th>Rule</th><th>Code fix</th></tr>
  </thead>
  <tbody>
    <tr v-for="rule in performance" :key="rule.id">
      <td><a :href="`./${rule.id}`">{{ rule.id }}</a></td>
      <td>{{ rule.title }}</td>
      <td>{{ rule.codeFix ? 'Yes' : '' }}</td>
    </tr>
  </tbody>
</table>

## Reliability

<table>
  <thead>
    <tr><th>ID</th><th>Rule</th><th>Code fix</th></tr>
  </thead>
  <tbody>
    <tr v-for="rule in reliability" :key="rule.id">
      <td><a :href="`./${rule.id}`">{{ rule.id }}</a></td>
      <td>{{ rule.title }}</td>
      <td>{{ rule.codeFix ? 'Yes' : '' }}</td>
    </tr>
  </tbody>
</table>

## Security

<table>
  <thead>
    <tr><th>ID</th><th>Rule</th><th>Code fix</th></tr>
  </thead>
  <tbody>
    <tr v-for="rule in security" :key="rule.id">
      <td><a :href="`./${rule.id}`">{{ rule.id }}</a></td>
      <td>{{ rule.title }}</td>
      <td>{{ rule.codeFix ? 'Yes' : '' }}</td>
    </tr>
  </tbody>
</table>

## Suggest a rule

Warden only adds rules that catch real problems with very few false positives, and that the .NET SDK's own analyzers
and Entity Framework Core's analyzers do not already report. [Compared with built-in analyzers](../guide/comparison)
shows where the line is.
[Open an issue](https://github.com/Mwaseemzakir/Warden/issues/new/choose) with an example of the code you would like
reported, or read [CONTRIBUTING.md](https://github.com/Mwaseemzakir/Warden/blob/main/CONTRIBUTING.md) to write one.
