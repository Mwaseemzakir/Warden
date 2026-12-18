import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { defineConfig, type HeadConfig } from 'vitepress'

// The site is served from https://mwaseemzakir.github.io/Warden/. GitHub Pages paths are case-sensitive, so the base
// must match the repository name exactly. Diagnostic help links (DiagnosticDescriptors.HelpLinkBase) point here too.
const siteUrl = 'https://mwaseemzakir.github.io/Warden/'
const base = '/Warden/'
const repoUrl = 'https://github.com/Mwaseemzakir/Warden'
const nugetUrl = 'https://www.nuget.org/packages/Warden.Analyzers'

const description =
  'Roslyn analyzers for .NET that catch slow Entity Framework Core queries, N+1 queries, DbContext misuse, SQL ' +
  'injection, open redirects and disabled security checks while you type and in every build. Free and open source.'

const rulesDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../rules')

interface Rule {
  id: string
  title: string
  cause: string
}

/** Every rule page in docs/rules, so a new page shows up in the sidebar without editing this file. */
function readRules(): Rule[] {
  return fs
    .readdirSync(rulesDir)
    .filter((file) => /^WRD\d{4}\.md$/.test(file))
    .sort()
    .map((file) => {
      const markdown = fs.readFileSync(path.join(rulesDir, file), 'utf8')
      const heading = markdown.match(/^# (WRD\d{4}): (.+)$/m)
      if (!heading) {
        throw new Error(`${file} must start with "# WRDxxxx: Title"`)
      }

      return { id: heading[1], title: heading[2].trim(), cause: firstParagraphOf(markdown, 'Cause') }
    })
}

/** The first paragraph of a "## Section", as plain text, for the page's meta description. */
function firstParagraphOf(markdown: string, section: string): string {
  const start = markdown.indexOf(`\n## ${section}\n`)
  if (start < 0) {
    return ''
  }

  const paragraph = markdown
    .slice(start + section.length + 5)
    .trim()
    .split(/\n\s*\n/)[0]

  return paragraph
    .replace(/\[([^\]]+)\]\([^)]+\)/g, '$1')
    .replace(/[`*_]/g, '')
    .replace(/\s+/g, ' ')
    .trim()
}

/** Search engines show about 155 characters of a description. */
function truncate(text: string, length = 155): string {
  if (text.length <= length) {
    return text
  }

  return text.slice(0, text.lastIndexOf(' ', length - 1)).replace(/[,;:.]$/, '') + '…'
}

function pageUrl(relativePath: string): string {
  return siteUrl + relativePath.replace(/(^|\/)index\.md$/, '$1').replace(/\.md$/, '')
}

const rules = readRules()
const rulesById = new Map(rules.map((rule) => [rule.id, rule]))
const ruleLinks = (prefix: string) =>
  rules.filter((rule) => rule.id.startsWith(prefix)).map((rule) => ({ text: `${rule.id}: ${rule.title}`, link: `/rules/${rule.id}` }))

export default defineConfig({
  lang: 'en-US',
  title: 'Warden',
  titleTemplate: ':title | Warden .NET Analyzers',
  description,
  base,
  cleanUrls: true,
  lastUpdated: true,
  sitemap: { hostname: siteUrl },
  srcExclude: ['**/node_modules/**'],

  head: [
    ['link', { rel: 'icon', type: 'image/svg+xml', href: `${base}logo.svg` }],
    ['link', { rel: 'icon', type: 'image/png', href: `${base}icon.png` }],
    ['meta', { name: 'theme-color', content: '#4338ca' }],
    ['meta', { name: 'author', content: 'Muhammad Waseem' }],
    ['meta', { property: 'og:type', content: 'website' }],
    ['meta', { property: 'og:site_name', content: 'Warden' }],
    ['meta', { property: 'og:locale', content: 'en_US' }],
    ['meta', { property: 'og:image', content: `${siteUrl}og-image.png` }],
    ['meta', { property: 'og:image:width', content: '1200' }],
    ['meta', { property: 'og:image:height', content: '630' }],
    ['meta', { name: 'twitter:card', content: 'summary_large_image' }],
    ['meta', { name: 'twitter:image', content: `${siteUrl}og-image.png` }],
  ],

  // Per-page SEO: a canonical URL, Open Graph and Twitter tags, and for rule pages a description taken from the
  // page's "Cause" section, so every rule has its own search snippet.
  transformPageData(pageData) {
    const rule = rulesById.get(path.basename(pageData.relativePath, '.md'))
    if (rule && !pageData.frontmatter.description) {
      pageData.frontmatter.description = truncate(`${rule.id}: ${rule.cause}`)
      pageData.description = pageData.frontmatter.description
    }

    const url = pageUrl(pageData.relativePath)
    const title = pageData.frontmatter.title ?? pageData.title ?? 'Warden'
    const pageDescription = pageData.frontmatter.description ?? description

    const head: HeadConfig[] = [
      ['link', { rel: 'canonical', href: url }],
      ['meta', { property: 'og:url', content: url }],
      ['meta', { property: 'og:title', content: title }],
      ['meta', { property: 'og:description', content: pageDescription }],
      ['meta', { name: 'twitter:title', content: title }],
      ['meta', { name: 'twitter:description', content: pageDescription }],
    ]

    if (pageData.relativePath === 'index.md') {
      head.push([
        'script',
        { type: 'application/ld+json' },
        JSON.stringify({
          '@context': 'https://schema.org',
          '@type': 'SoftwareApplication',
          name: 'Warden.Analyzers',
          description,
          url: siteUrl,
          downloadUrl: nugetUrl,
          codeRepository: repoUrl,
          applicationCategory: 'DeveloperApplication',
          operatingSystem: 'Windows, Linux, macOS',
          programmingLanguage: 'C#',
          license: 'https://opensource.org/licenses/MIT',
          author: { '@type': 'Person', name: 'Muhammad Waseem' },
          offers: { '@type': 'Offer', price: '0', priceCurrency: 'USD' },
        }),
      ])
    }

    pageData.frontmatter.head = [...(pageData.frontmatter.head ?? []), ...head]
  },

  themeConfig: {
    logo: '/logo.svg',

    nav: [
      { text: 'Guide', link: '/guide/getting-started', activeMatch: '/guide/' },
      { text: 'Rules', link: '/rules/', activeMatch: '/rules/' },
      { text: 'Release notes', link: `${repoUrl}/blob/main/RELEASE_NOTES.md` },
      { text: 'NuGet', link: nugetUrl },
    ],

    sidebar: [
      {
        text: 'Guide',
        items: [
          { text: 'Getting started', link: '/guide/getting-started' },
          { text: 'Configuration', link: '/guide/configuration' },
          { text: 'Adopting in an existing codebase', link: '/guide/adopting' },
          { text: 'CI and code scanning', link: '/guide/ci' },
          { text: 'Compared with built-in analyzers', link: '/guide/comparison' },
          { text: 'All rules', link: '/rules/' },
        ],
      },
      { text: 'Performance rules', items: ruleLinks('WRD1') },
      { text: 'Reliability rules', items: ruleLinks('WRD2') },
      { text: 'Security rules', items: ruleLinks('WRD5') },
    ],

    socialLinks: [{ icon: 'github', link: repoUrl }],

    editLink: {
      pattern: `${repoUrl}/edit/main/docs/:path`,
      text: 'Edit this page on GitHub',
    },

    search: { provider: 'local' },

    outline: { level: [2, 3] },

    footer: {
      message: 'Released under the MIT License.',
      copyright: 'Copyright © Muhammad Waseem',
    },
  },
})
