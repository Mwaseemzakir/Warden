import fs from 'node:fs'
import path from 'node:path'

/** One rule, read from its page in docs/rules. */
export interface Rule {
  id: string
  title: string
  category: string
  severity: string
  codeFix: boolean
}

declare const data: Rule[]
export { data }

/** Builds the rules table from the rule pages themselves, so it never goes out of date. */
export default {
  watch: ['./WRD*.md'],
  load(files: string[]): Rule[] {
    return files
      .filter((file) => /^WRD\d{4}\.md$/.test(path.basename(file)))
      .sort()
      .map((file) => {
        const markdown = fs.readFileSync(file, 'utf8')
        const property = (name: string) => markdown.match(new RegExp(`^\\| ${name} \\| (.+?) \\|$`, 'm'))?.[1] ?? ''
        const heading = markdown.match(/^# (WRD\d{4}): (.+)$/m)

        return {
          id: heading?.[1] ?? path.basename(file, '.md'),
          title: heading?.[2].trim() ?? '',
          category: property('Category'),
          severity: property('Default severity'),
          codeFix: property('Code fix') === 'Yes',
        }
      })
  },
}
