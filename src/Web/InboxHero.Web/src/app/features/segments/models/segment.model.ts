export interface Segment {
  id: string;
  tenantId: string;
  name: string;
  criteria: Criteria;
  contactCount: number;
  contactCountUpdatedAt?: string;
  createdAt: string;
  lastModifiedAt?: string;
}

export interface Criteria {
  field?: string;
  value?: string;
  operation?: CriteriaOperation;
  segmentOperation?: SegmentOperation;
  subCriteria?: Criteria[];
}

export type CriteriaOperation =
  | 'Equals'
  | 'NotEquals'
  | 'Contains'
  | 'GreaterThan'
  | 'LessThan'
  | 'HasOpenedCampaign'
  | 'HasNotOpenedCampaign'
  | 'HasClickedLink'
  | 'HasNotClickedLink'
  | 'HasClickedSpecificLink'
  | 'HasNotClickedSpecificLink'
  | 'HasFailedCampaignDelivery';

export const ENGAGEMENT_OPERATIONS: readonly CriteriaOperation[] = [
  'HasOpenedCampaign',
  'HasNotOpenedCampaign',
  'HasClickedLink',
  'HasNotClickedLink',
  'HasClickedSpecificLink',
  'HasNotClickedSpecificLink',
  'HasFailedCampaignDelivery'
];

export function isEngagementOperation(op?: CriteriaOperation | string | null): boolean {
  return !!op && (ENGAGEMENT_OPERATIONS as readonly string[]).includes(op);
}

export function normalizeGuidD(raw?: string | null): string {
  const trimmed = (raw ?? '').trim();
  if (/^[0-9a-fA-F]{32}$/.test(trimmed)) {
    return trimmed
      .replace(/^([0-9a-fA-F]{8})([0-9a-fA-F]{4})([0-9a-fA-F]{4})([0-9a-fA-F]{4})([0-9a-fA-F]{12})$/, '$1-$2-$3-$4-$5')
      .toLowerCase();
  }
  return trimmed;
}

export type SegmentOperation = 'And' | 'Or';

export interface CreateSegmentRequest {
  name: string;
  criteria: Criteria;
}

export interface UpdateSegmentRequest {
  name: string;
  criteria: Criteria;
}
