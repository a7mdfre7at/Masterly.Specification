// @ts-check
// Docusaurus configuration for the Masterly.Specification documentation site.
// See: https://docusaurus.io/docs/api/docusaurus-config

import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {themes as prismThemes} from 'prism-react-renderer';

const repositoryUrl = 'https://github.com/a7mdfre7at/Masterly.Specification';

// The package version has one source of truth: <Version> in the core project file.
const siteDirectory = path.dirname(fileURLToPath(import.meta.url));
const projectFile = path.join(siteDirectory, '..', 'src', 'Masterly.Specification', 'Masterly.Specification.csproj');
const versionMatch = /<Version>([^<]+)<\/Version>/.exec(fs.readFileSync(projectFile, 'utf8'));
if (!versionMatch) {
  throw new Error('Masterly.Specification.csproj has no <Version> element.');
}
const packageVersion = versionMatch[1].trim();
const majorMinor = packageVersion.split('.').slice(0, 2).join('.');

/** @type {import('@docusaurus/types').Config} */
const config = {
  title: 'Masterly.Specification',
  tagline: 'Say it once. Query anywhere.',
  favicon: 'img/favicon.svg',

  future: {
    v4: true,
  },

  url: 'https://a7mdfre7at.github.io',
  baseUrl: '/Masterly.Specification/',
  organizationName: 'a7mdfre7at',
  projectName: 'Masterly.Specification',
  trailingSlash: false,

  onBrokenLinks: 'throw',
  onBrokenAnchors: 'throw',

  customFields: {
    packageVersion,
    repositoryUrl,
  },

  markdown: {
    // .md files are plain CommonMark, so C# generics such as ISpecification<T> need no escaping.
    format: 'detect',
    mermaid: true,
    hooks: {
      onBrokenMarkdownLinks: 'throw',
    },
  },

  headTags: [
    {tagName: 'link', attributes: {rel: 'preconnect', href: 'https://fonts.googleapis.com'}},
    {tagName: 'link', attributes: {rel: 'preconnect', href: 'https://fonts.gstatic.com', crossorigin: 'anonymous'}},
  ],

  stylesheets: [
    'https://fonts.googleapis.com/css2?family=Funnel+Display:wght@500;600;700&family=Funnel+Sans:ital,wght@0,400;0,500;0,600;0,700;1,400&family=JetBrains+Mono:wght@400;500;600&display=swap',
  ],

  i18n: {
    defaultLocale: 'en',
    locales: ['en'],
  },

  presets: [
    [
      'classic',
      /** @type {import('@docusaurus/preset-classic').Options} */
      ({
        docs: {
          // The pages live in the repository's docs folder, so they can be read on GitHub as well.
          path: '../docs',
          // docs/README.md is the index for readers on GitHub; the review records are not documentation.
          exclude: ['README.md', 'reviews/**', 'runs/**'],
          sidebarPath: './sidebars.js',
          editUrl: ({docPath}) => `${repositoryUrl}/edit/master/docs/${docPath}`,
          showLastUpdateTime: true,
        },
        blog: false,
        theme: {
          customCss: './src/css/custom.css',
        },
      }),
    ],
  ],

  themes: [
    '@docusaurus/theme-mermaid',
    [
      '@easyops-cn/docusaurus-search-local',
      /** @type {import('@easyops-cn/docusaurus-search-local').PluginOptions} */
      ({
        hashed: true,
        indexBlog: false,
        docsDir: '../docs',
        docsRouteBasePath: '/docs',
        highlightSearchTermsOnTargetPage: true,
        explicitSearchResultPath: true,
        searchResultLimits: 10,
        searchBarShortcutHint: true,
      }),
    ],
  ],

  themeConfig:
    /** @type {import('@docusaurus/preset-classic').ThemeConfig} */
    ({
      image: 'img/social-preview.png',
      metadata: [
        {name: 'keywords', content: '.NET, C#, specification pattern, LINQ, expression trees, Entity Framework Core, query specification, filters, predicates'},
      ],
      colorMode: {
        defaultMode: 'dark',
        respectPrefersColorScheme: true,
      },
      announcementBar: {
        id: `release-${majorMinor}`,
        content: `<strong>Version ${packageVersion}</strong> targets .NET 8, .NET 10 and .NET 11. <a href="/Masterly.Specification/docs/reference/upgrading-from-2x">Upgrading from 2.x</a>`,
        isCloseable: true,
      },
      docs: {
        sidebar: {
          hideable: true,
          autoCollapseCategories: false,
        },
      },
      tableOfContents: {
        minHeadingLevel: 2,
        maxHeadingLevel: 3,
      },
      navbar: {
        title: 'Masterly.Specification',
        hideOnScroll: false,
        logo: {
          alt: '',
          src: 'img/logo.svg',
          width: 28,
          height: 28,
        },
        items: [
          {type: 'docSidebar', sidebarId: 'docs', position: 'left', label: 'Docs'},
          {to: '/docs/guides/examples', label: 'Examples', position: 'left'},
          {to: '/docs/reference/api-core', label: 'API', position: 'left'},
          {
            type: 'html',
            position: 'right',
            value: `<a class="navbar-version" href="${repositoryUrl}/blob/master/CHANGELOG.md" title="Changelog">v${packageVersion}</a>`,
          },
          {
            href: 'https://www.nuget.org/packages/Masterly.Specification',
            position: 'right',
            className: 'navbar-icon-link navbar-icon-link--nuget',
            'aria-label': 'NuGet package',
          },
          {
            href: repositoryUrl,
            position: 'right',
            className: 'navbar-icon-link navbar-icon-link--github',
            'aria-label': 'GitHub repository',
          },
        ],
      },
      footer: {
        style: 'dark',
        links: [
          {
            title: 'Learn',
            items: [
              {label: 'Quick start', to: '/docs/getting-started/quick-start'},
              {label: 'Combining specifications', to: '/docs/core/combining'},
              {label: 'Query specifications', to: '/docs/querying/query-specifications'},
              {label: 'Examples', to: '/docs/guides/examples'},
            ],
          },
          {
            title: 'Reference',
            items: [
              {label: 'Core API', to: '/docs/reference/api-core'},
              {label: 'Entity Framework Core API', to: '/docs/reference/api-entity-framework'},
              {label: 'Upgrading from 2.x', to: '/docs/reference/upgrading-from-2x'},
              {label: 'Changelog', href: `${repositoryUrl}/blob/master/CHANGELOG.md`},
            ],
          },
          {
            title: 'Project',
            items: [
              {label: 'GitHub', href: repositoryUrl},
              {label: 'Issues', href: `${repositoryUrl}/issues`},
              {label: 'NuGet', href: 'https://www.nuget.org/packages?q=Masterly.Specification'},
            ],
          },
        ],
        copyright: `MIT licensed · © ${new Date().getFullYear()} Ahmad Omar Al-Freihat`,
      },
      mermaid: {
        // One palette that reads on both the light and the dark background.
        theme: {light: 'base', dark: 'base'},
        options: {
          themeVariables: {
            fontFamily: "'Funnel Sans', ui-sans-serif, system-ui, sans-serif",
            primaryColor: '#2a1566',
            primaryTextColor: '#f4f0ff',
            primaryBorderColor: '#a78bfa',
            secondaryColor: '#12082b',
            tertiaryColor: '#12082b',
            lineColor: '#a78bfa',
            edgeLabelBackground: '#12082b',
          },
        },
      },
      prism: {
        theme: prismThemes.oneLight,
        darkTheme: prismThemes.oneDark,
        additionalLanguages: ['csharp', 'bash', 'json', 'sql'],
      },
    }),
};

export default config;
