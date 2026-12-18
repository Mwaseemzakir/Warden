// Summarizes the SARIF logs of a corpus run: Warden findings per rule and per repository, a few examples of each rule
// to review for false positives, and any crash of a Warden analyzer (AD0001), which fails the run.
//
//   node eng/corpus/summarize.mjs <folder> [--examples 5]
//
// <folder> holds one subfolder per repository, each with the .sarif logs of its build and, optionally, a status.json
// ({ "name": "...", "build": "success" | "failure" }) written by the workflow. Logs directly in <folder> count as one
// repository named after the folder. The summary is printed, and appended to $GITHUB_STEP_SUMMARY when it is set.

import fs from 'node:fs'
import path from 'node:path'

const args = process.argv.slice(2)
const root = args.find((arg) => !arg.startsWith('--'))
const examplesPerRule = Number(args[args.indexOf('--examples') + 1]) || 5

if (!root || !fs.existsSync(root)) {
  console.error('Usage: node eng/corpus/summarize.mjs <folder with SARIF logs> [--examples 5]')
  process.exit(2)
}

/** Every file under `folder` whose name ends with `extension`. */
function filesUnder(folder, extension) {
  return fs.readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const full = path.join(folder, entry.name)
    if (entry.isDirectory()) {
      return filesUnder(full, extension)
    }

    return entry.name.endsWith(extension) ? [full] : []
  })
}

/** The repositories: subfolders of `root`, or `root` itself when the logs are directly in it. */
function repositories() {
  const folders = fs
    .readdirSync(root, { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => path.join(root, entry.name))

  const direct = fs.readdirSync(root).some((name) => name.endsWith('.sarif'))
  return direct || folders.length === 0 ? [root] : folders
}

function readJson(file) {
  // The compiler writes a byte order mark on some platforms.
  return JSON.parse(fs.readFileSync(file, 'utf8').replace(/^﻿/, ''))
}

/** A location as "path:line", with the path made relative to the cloned repository where possible. */
function describeLocation(result) {
  const location = result.locations?.[0]?.physicalLocation
  if (!location) {
    return '(no location)'
  }

  const uri = decodeURIComponent(location.artifactLocation?.uri ?? '')
  const file = uri.replace(/^file:\/\/\/?/, '').replace(/^.*?\/target\//, '')
  return `${file}:${location.region?.startLine ?? '?'}`
}

const findings = []
const crashes = []
const builds = []

for (const folder of repositories()) {
  const statusFile = path.join(folder, 'status.json')
  const status = fs.existsSync(statusFile) ? readJson(statusFile) : {}
  const name = status.name ?? path.basename(folder)
  const logs = filesUnder(folder, '.sarif')
  builds.push({ name, build: status.build ?? 'unknown', logs: logs.length })

  // The same file can be compiled for several target frameworks: count each finding once.
  const seen = new Set()
  for (const log of logs) {
    let sarif
    try {
      sarif = readJson(log)
    } catch (error) {
      console.error(`Skipping ${log}: ${error.message}`)
      continue
    }

    for (const run of sarif.runs ?? []) {
      for (const result of run.results ?? []) {
        const message = result.message?.text ?? ''
        if (result.ruleId === 'AD0001' && /\bWarden\./.test(message)) {
          crashes.push({ repo: name, location: describeLocation(result), message })
          continue
        }

        if (!result.ruleId?.startsWith('WRD')) {
          continue
        }

        const location = describeLocation(result)
        const key = `${result.ruleId}|${location}`
        if (seen.has(key)) {
          continue
        }

        seen.add(key)
        findings.push({ repo: name, rule: result.ruleId, location, message })
      }
    }
  }
}

const repoNames = builds.map((build) => build.name)
const rules = [...new Set(findings.map((finding) => finding.rule))].sort()
const lines = []

lines.push('# Warden corpus run', '')
lines.push('| Repository | Build | SARIF logs | Findings |', '|---|---|---|---|')
for (const build of builds) {
  const count = findings.filter((finding) => finding.repo === build.name).length
  lines.push(`| ${build.name} | ${build.build} | ${build.logs} | ${count} |`)
}

lines.push('', '## Findings per rule', '')
if (rules.length === 0) {
  lines.push('No findings.')
} else {
  lines.push(`| Rule | Total | ${repoNames.join(' | ')} |`, `|---|---|${repoNames.map(() => '---').join('|')}|`)
  for (const rule of rules) {
    const ofRule = findings.filter((finding) => finding.rule === rule)
    const perRepo = repoNames.map((repo) => ofRule.filter((finding) => finding.repo === repo).length || '')
    lines.push(`| ${rule} | ${ofRule.length} | ${perRepo.join(' | ')} |`)
  }

  lines.push('', '## Examples to review', '')
  for (const rule of rules) {
    lines.push(`### ${rule}`, '')
    for (const finding of findings.filter((item) => item.rule === rule).slice(0, examplesPerRule)) {
      lines.push(`- ${finding.repo}: \`${finding.location}\`: ${finding.message}`)
    }

    lines.push('')
  }
}

lines.push('## Analyzer crashes', '')
if (crashes.length === 0) {
  lines.push('None.')
} else {
  for (const crash of crashes) {
    lines.push(`- ${crash.repo}: \`${crash.location}\``, '', '  ```text', `  ${crash.message.split('\n').join('\n  ')}`, '  ```', '')
  }
}

const summary = lines.join('\n') + '\n'
process.stdout.write(summary)
if (process.env.GITHUB_STEP_SUMMARY) {
  fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, summary)
}

fs.writeFileSync(path.join(root, 'findings.json'), JSON.stringify({ builds, findings, crashes }, null, 2))

if (crashes.length > 0) {
  console.error(`${crashes.length} Warden analyzer crash(es): see "Analyzer crashes" above.`)
  process.exit(1)
}
