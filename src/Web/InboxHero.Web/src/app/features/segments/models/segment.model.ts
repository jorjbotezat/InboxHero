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

export type CriteriaOperation = 'Equals' | 'Contains' | 'StartsWith' | 'EndsWith' | 'GreaterThan' | 'LessThan';
export type SegmentOperation = 'And' | 'Or';

export interface CreateSegmentRequest {
  name: string;
  criteria: Criteria;
}

export interface UpdateSegmentRequest {
  name: string;
  criteria: Criteria;
}
