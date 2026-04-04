# Proposal: Enhancing Domain Integrity with Value Objects

This document identifies **all** candidates for replacing primitive types with Value Objects across the InboxHero ecosystem.

## 1. Strongly-Typed IDs (Domain Identifiers)
Replacing `Guid` with specific types to prevent parameter-swapping bugs and enforce "Non-Empty" invariants.

| Entity | Proposed Type | Usage |
| :--- | :--- | :--- |
| **Global** | `TenantId` | Pervasive isolation across all services. |
| **Campaign** | `CampaignId` | Primary identifier for campaign lifecycle. |
| **Contact** | `ContactId` | Primary identifier for contact management and ES. |
| **Segment** | `SegmentId` | Audience definition identifier. |
| **Template** | `TemplateId` | Design and metadata identifier. |
| **Link** | `LinkId` | Analytics tracking for rewritten URLs. |
| **Snapshot** | `CampaignSnapshotId` | Immutable audit copy identifier in Analytics. |
| **Image** | `ImageId` | Asset identifier in Email Template Service. |

## 2. Cross-Cutting Business Value Objects (Shared Kernel)
Objects encapsulating validation logic used across service boundaries.

| Current Primitive | Proposed Value Object | Logic to Encapsulate |
| :--- | :--- | :--- |
| `string email` | `EmailAddress` | Format validation, lowercase normalization. |
| `string url` | `Url` | Absolute URI validation, domain allow-listing. |
| `string subject` | `SubjectLine` | Max length (255), liquid tag safety, newline stripping. |
| `string name` | `PersonName` | First/Last name trimming and character rules. |

## 3. Service-Specific Business Value Objects

### Campaign Service
| Property | Proposed VO | Why? |
| :--- | :--- | :--- |
| `Campaign.Name` | `CampaignName` | Enforce mandatory non-empty naming (max 200). |
| `Campaign.FromName` | `SenderName` | Validate friendly sender name format. |

### Email Template Service
| Property | Proposed VO | Why? |
| :--- | :--- | :--- |
| `EmailTemplate.HtmlBlobPath`| `BlobPath` | Validate Azure Blob path structure. |
| `ImageInfo.FileName` | `FileName` | Prevent path traversal and illegal characters. |
| `ImageInfo.SizeBytes` | `FileSize` | Prevent negative sizes; add unit conversion logic. |

### Analytics Service
| Property | Proposed VO | Why? |
| :--- | :--- | :--- |
| `AnalyticsEvent.UserAgent` | `UserAgentString` | Safely truncate or classify device type. |
| `AnalyticsEvent.IpHash` | `IpHash` | HMAC-SHA256 format and length verification (analytics-specific, not shared). |
| `TrackingEndpoint.Signature` | `HmacSignature` | Enforce format; prevent raw string comparisons in HMAC validation. |

### Segmentation Service
| Property | Proposed VO | Why? |
| :--- | :--- | :--- |
| `Criteria.Value` | `CriteriaValue` | Logic to parse and validate strings based on Op. |

### Engagement Projection Service
| Property | Proposed VO | Why? |
| :--- | :--- | :--- |
| `Interaction.OpenCount` | `Counter` | Enforce value is always `>= 0`. Incrementing is an aggregate invariant, not a VO concern. |

## 4. Implementation Strategy

### Standardizing the Pattern
1. All objects inherit from `ValueObject` base class.
2. All objects are `sealed` and `readonly`.
3. Use **C# 12 Primary Constructors** for brevity where possible.

### Persistence Mapping
- **Relational (PostgreSQL/SQL Server)**: Use `ComplexProperty` (EF Core 8+) for business VOs and `HasConversion` for IDs.
- **NoSQL (Cosmos DB)**: Standard JSON serialization handles VOs via custom `JsonConverter`.
- **Search (Elasticsearch)**: Map VOs to keyword or text fields via the `IEventIndex` selectors.
