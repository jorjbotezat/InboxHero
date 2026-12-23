import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const catalogRoot = path.resolve(__dirname, '..');
const repoRoot = path.resolve(catalogRoot, '..', '..');

const checkOnly = process.argv.includes('--check');

/**
 * Canonical production .proto files centralized under src/Shared/InboxHero.Grpc.Contracts/Protos/.
 * Dev-only *_seed.proto files in owning services are intentionally excluded.
 */
const PROTO_SYNC_MAP = [
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Contacts/contact_export.proto',
    target: 'domains/AudienceSegmentation/services/InboxHeroContactManagementApi/specs/contact_export.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Contacts/contact_lookup.proto',
    target: 'domains/AudienceSegmentation/services/InboxHeroContactManagementApi/specs/contact_lookup.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Contacts/contact_schema.proto',
    target: 'domains/AudienceSegmentation/services/InboxHeroContactManagementApi/specs/contact_schema.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Segments/getSegment.proto',
    target: 'domains/AudienceSegmentation/services/InboxHeroSegmentationService/specs/getSegment.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Segments/listSegmentContacts.proto',
    target: 'domains/AudienceSegmentation/services/InboxHeroSegmentationService/specs/listSegmentContacts.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/EmailTemplates/getHtmlEmailTemplate.proto',
    target: 'domains/TemplatesContent/services/InboxHeroEmailTemplateService/specs/getHtmlEmailTemplate.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Campaigns/listCampaigns.proto',
    target: 'domains/CampaignDelivery/services/InboxHeroCampaignService/specs/listCampaigns.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Campaigns/journey_campaigns.proto',
    target: 'domains/CampaignDelivery/services/InboxHeroCampaignService/specs/journey_campaigns.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Analytics/campaign_targets.proto',
    target: 'domains/AnalyticsProjections/services/InboxHeroAnalyticsService/specs/campaign_targets.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Analytics/engagement.proto',
    target: 'domains/AnalyticsProjections/services/InboxHeroAnalyticsService/specs/engagement.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Analytics/journey_engagement.proto',
    target: 'domains/AnalyticsProjections/services/InboxHeroAnalyticsService/specs/journey_engagement.proto',
  },
  {
    source: 'src/Shared/InboxHero.Grpc.Contracts/Protos/Analytics/tracking.proto',
    target: 'domains/AnalyticsProjections/services/InboxHeroAnalyticsService/specs/tracking.proto',
  },
];

function normalizeLineEndings(content) {
  return content.replace(/\r\n/g, '\n');
}

function collectProtoBasenames(dir, results = new Set()) {
  if (!fs.existsSync(dir)) return results;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const fullPath = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      if (entry.name === 'bin' || entry.name === 'obj' || entry.name === 'node_modules') continue;
      collectProtoBasenames(fullPath, results);
    } else if (entry.isFile() && entry.name.endsWith('.proto') && !entry.name.endsWith('_seed.proto')) {
      results.add(entry.name);
    }
  }
  return results;
}

function syncOrCheckProtos(errors) {
  const mappedBasenames = new Set(PROTO_SYNC_MAP.map((m) => path.basename(m.source)));
  const centralProtosDir = path.join(repoRoot, 'src', 'Shared', 'InboxHero.Grpc.Contracts', 'Protos');
  const discoveredCentralBasenames = collectProtoBasenames(centralProtosDir);

  for (const name of discoveredCentralBasenames) {
    if (!mappedBasenames.has(name)) {
      errors.push(
        `Unmapped production .proto file discovered in src/Shared/InboxHero.Grpc.Contracts/Protos: "${name}". Add it to PROTO_SYNC_MAP in docs/eventcatalog/scripts/sync-and-validate.mjs.`
      );
    }
  }

  const strayServiceProtos = collectProtoBasenames(path.join(repoRoot, 'src', 'Services'));
  for (const name of strayServiceProtos) {
    errors.push(
      `Production .proto file "${name}" must live in src/Shared/InboxHero.Grpc.Contracts/Protos/ (only *_seed.proto files belong in src/Services).`
    );
  }

  let syncedCount = 0;
  for (const { source, target } of PROTO_SYNC_MAP) {
    const sourceAbs = path.join(repoRoot, source);
    const targetAbs = path.join(catalogRoot, target);

    if (!fs.existsSync(sourceAbs)) {
      errors.push(`Missing source .proto file: ${source}`);
      continue;
    }

    const sourceContent = normalizeLineEndings(fs.readFileSync(sourceAbs, 'utf8'));
    const targetExists = fs.existsSync(targetAbs);
    const targetContent = targetExists ? normalizeLineEndings(fs.readFileSync(targetAbs, 'utf8')) : null;

    if (!targetExists || targetContent !== sourceContent) {
      if (checkOnly) {
        errors.push(
          `Proto drift detected: ${target} is ${targetExists ? 'out of sync with' : 'missing copy of'} ${source}. Run "npm --prefix docs/eventcatalog run sync".`
        );
      } else {
        fs.mkdirSync(path.dirname(targetAbs), { recursive: true });
        fs.writeFileSync(targetAbs, sourceContent, 'utf8');
        syncedCount++;
      }
    }
  }

  console.log(
    checkOnly
      ? `Checked ${PROTO_SYNC_MAP.length} canonical .proto contracts.`
      : `Synced ${syncedCount} updated .proto contract(s) (${PROTO_SYNC_MAP.length} total).`
  );
}

function validateTopicChannels(errors) {
  const topicNamesPath = path.join(repoRoot, 'src', 'Aspire', 'InboxHero.Shared.Aspire', 'TopicNames.cs');
  if (!fs.existsSync(topicNamesPath)) {
    errors.push(`TopicNames.cs not found at ${topicNamesPath}`);
    return;
  }

  const source = fs.readFileSync(topicNamesPath, 'utf8');
  const topicRegex = /public\s+const\s+string\s+\w+\s*=\s*"([^"]+)"\s*;/g;
  const codeTopics = new Set();
  for (const match of source.matchAll(topicRegex)) {
    codeTopics.add(match[1]);
  }

  if (codeTopics.size === 0) {
    errors.push('No topic constants were parsed from TopicNames.cs.');
    return;
  }

  const channelsDir = path.join(catalogRoot, 'channels');
  const catalogTopics = new Set();
  if (fs.existsSync(channelsDir)) {
    for (const entry of fs.readdirSync(channelsDir, { withFileTypes: true })) {
      if (entry.isDirectory() && fs.existsSync(path.join(channelsDir, entry.name, 'index.mdx'))) {
        catalogTopics.add(entry.name);
      }
    }
  }

  for (const topic of codeTopics) {
    if (!catalogTopics.has(topic)) {
      errors.push(
        `Missing EventCatalog channel for TopicNames constant "${topic}". Expected docs/eventcatalog/channels/${topic}/index.mdx.`
      );
    }
  }

  for (const channel of catalogTopics) {
    if (!codeTopics.has(channel)) {
      errors.push(
        `Orphaned EventCatalog channel "${channel}" in docs/eventcatalog/channels/ not present in TopicNames.cs.`
      );
    }
  }

  console.log(`Validated ${codeTopics.size} Kafka topics from TopicNames.cs against EventCatalog channels.`);
}

const errors = [];
syncOrCheckProtos(errors);
validateTopicChannels(errors);

if (errors.length > 0) {
  console.error('\nEventCatalog schema/topic drift check FAILED:\n');
  for (const err of errors) {
    console.error(`  - ${err}`);
  }
  process.exit(1);
}

console.log('EventCatalog sync & drift validation passed.');
