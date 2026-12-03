/** @type {import('@eventcatalog/core/bin/eventcatalog.config').Config} */
export default {
  cId: 'a4ce65eb-2625-437a-a5ef-f56984459143',
  // required by eventcatalog
  tsd: 1796333735701,
  title: 'InboxHero EventCatalog',
  tagline: 'Interactive Architecture, Domain & Event Catalog for the InboxHero Email Marketing Platform',
  organizationName: 'InboxHero',
  homepageLink: 'https://jorjbotezat.github.io/InboxHero/',
  editUrl: 'https://github.com/jorjbotezat/InboxHero/edit/master/docs/eventcatalog',
  base: '/InboxHero',
  trailingSlash: false,
  output: 'static',
  logo: {
    alt: 'InboxHero Logo',
    src: '/logo.svg',
    text: 'InboxHero',
  },
  docs: {
    sidebar: {
      type: 'LIST_VIEW',
    },
  },
  mermaid: {
    iconPacks: ['logos'],
  },
  rss: {
    enabled: false,
  },
  llmsTxt: {
    enabled: true,
  },
};
