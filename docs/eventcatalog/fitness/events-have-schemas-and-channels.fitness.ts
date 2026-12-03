import { defineFitnessFunction } from '@eventcatalog/fitness';

export default defineFitnessFunction({
  id: 'events-have-schemas-and-channels',
  name: 'Every event defines a schema and is routed through a Kafka channel',
  description: 'Prevents undocumented event payloads or unrouted event producers from drifting into the catalog.',
  severity: 'error',

  async run({ catalog }) {
    const events = (await catalog.getEvents({ latestOnly: true })) ?? [];
    const services = (await catalog.getServices({ latestOnly: true })) ?? [];

    const violations = [];

    for (const event of events) {
      if (!event.schemaPath && (!event.schemas || event.schemas.length === 0)) {
        violations.push({
          message: `Event "${event.name}" (${event.id}) does not attach a schema file.`,
          resources: [{ type: 'event' as const, id: event.id, version: event.version }],
          suggestion: 'Add a schema.json file beside index.mdx and reference it via schemaPath.',
        });
      }
    }

    for (const service of services) {
      for (const sent of service.sends ?? []) {
        if (!sent.to || sent.to.length === 0) {
          violations.push({
            message: `Service "${service.name}" sends "${sent.id}" without specifying a target Kafka channel (to).`,
            resources: [
              { type: 'service' as const, id: service.id, version: service.version },
              { type: 'event' as const, id: sent.id },
            ],
            suggestion: 'Add a to: [{ id: <kafka-topic> }] entry under sends in the service frontmatter.',
          });
        }
      }
    }

    return violations;
  },
});
