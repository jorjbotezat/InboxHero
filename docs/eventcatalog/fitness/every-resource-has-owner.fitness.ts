import { defineFitnessFunction } from '@eventcatalog/fitness';

export default defineFitnessFunction({
  id: 'every-resource-has-owner',
  name: 'Every domain, service, channel, and event has a valid owner',
  description: 'Ensures clear team/user accountability across all InboxHero architecture resources.',
  severity: 'error',

  async run({ catalog }) {
    const teams = new Set(((await catalog.getTeams()) ?? []).map((t) => t.id));
    const users = new Set(((await catalog.getUsers()) ?? []).map((u) => u.id));
    const validOwners = new Set([...teams, ...users]);

    const domains = (await catalog.getDomains({ latestOnly: true })) ?? [];
    const services = (await catalog.getServices({ latestOnly: true })) ?? [];
    const channels = (await catalog.getChannels({ latestOnly: true })) ?? [];
    const events = (await catalog.getEvents({ latestOnly: true })) ?? [];

    const resources = [
      ...domains.map((r) => ({ type: 'domain' as const, resource: r })),
      ...services.map((r) => ({ type: 'service' as const, resource: r })),
      ...channels.map((r) => ({ type: 'channel' as const, resource: r })),
      ...events.map((r) => ({ type: 'event' as const, resource: r })),
    ];

    const violations = [];
    for (const { type, resource } of resources) {
      const owners = resource.owners ?? [];
      if (owners.length === 0) {
        violations.push({
          message: `${type} "${resource.name}" (${resource.id}) has no owners.`,
          resources: [{ type, id: resource.id, version: resource.version }],
          suggestion: 'Add at least one team or user ID to the owners frontmatter field.',
        });
        continue;
      }

      for (const owner of owners) {
        const ownerId = typeof owner === 'string' ? owner : owner.id;
        if (!validOwners.has(ownerId)) {
          violations.push({
            message: `${type} "${resource.name}" references unknown owner "${ownerId}".`,
            resources: [{ type, id: resource.id, version: resource.version }],
            suggestion: 'Reference an existing team in teams/ or user in users/.',
          });
        }
      }
    }

    return violations;
  },
});
