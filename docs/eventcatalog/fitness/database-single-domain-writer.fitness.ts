import { defineFitnessFunction } from '@eventcatalog/fitness';

export default defineFitnessFunction({
  id: 'database-single-domain-writer',
  name: 'Authoritative databases are written to by a single domain (ADR 0002)',
  description: 'Enforces InboxHero polyglot persistence and microservice database ownership so domains communicate via Kafka or gRPC instead of shared database writes.',
  severity: 'error',

  async run({ catalog }) {
    const domains = (await catalog.getDomains({ latestOnly: true })) ?? [];
    const services = (await catalog.getServices({ latestOnly: true })) ?? [];
    const containers = (await catalog.getDataStores({ latestOnly: true })) ?? [];

    const serviceToDomain = new Map<string, string>();
    for (const domain of domains) {
      for (const svc of domain.services ?? []) {
        serviceToDomain.set(svc.id, domain.id);
      }
    }

    const authoritativeDbIds = new Set(
      containers
        .filter((c) => c.container_type === 'database' && c.authoritative !== false)
        .map((c) => c.id)
    );

    const writersByDb = new Map<string, Array<{ serviceId: string; serviceVersion: string; domainId: string }>>();
    for (const service of services) {
      const domainId = serviceToDomain.get(service.id) ?? 'unassigned';
      for (const target of service.writesTo ?? []) {
        if (!authoritativeDbIds.has(target.id)) continue;
        const list = writersByDb.get(target.id) ?? [];
        list.push({ serviceId: service.id, serviceVersion: service.version, domainId });
        writersByDb.set(target.id, list);
      }
    }

    const violations = [];
    for (const [dbId, writers] of writersByDb.entries()) {
      const uniqueDomains = new Set(writers.map((w) => w.domainId));
      if (uniqueDomains.size > 1) {
        violations.push({
          message: `Authoritative database "${dbId}" is written to by multiple domains: ${[...uniqueDomains].join(', ')}.`,
          resources: [
            { type: 'container' as const, id: dbId },
            ...writers.map((w) => ({ type: 'service' as const, id: w.serviceId, version: w.serviceVersion })),
          ],
          suggestion: 'Restrict writes to a single owning domain and integrate across domains via Kafka events or gRPC.',
        });
      }
    }

    return violations;
  },
});
