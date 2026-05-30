/** @type {import('@eventcatalog/core/bin/eventcatalog.config').Config} */
export default {
  cId: 'inboxhero-event-catalog',
  title: 'InboxHero Event Catalog',
  tagline: 'Event-driven architecture documentation for the InboxHero email marketing platform',
  organizationName: 'InboxHero',
  homepageLink: 'https://github.com/jorjbotezat/InboxHero',
  editUrl: 'https://github.com/jorjbotezat/InboxHero/edit/main/docs/eventcatalog',
  trailingSlash: false,
  primaryCTA: {
    label: 'Explore Events',
    href: '/events',
  },
  secondaryCTA: {
    label: 'View Services',
    href: '/services',
  },
  // Kafka topics are modeled as channels
  // Services produce/consume events through these channels via the Outbox Pattern
  generators: [],
};
