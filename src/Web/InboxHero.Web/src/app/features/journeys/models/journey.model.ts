export type JourneyStatus = 'Draft' | 'Active' | 'Paused' | 'Stopped';
export type ReEnrollmentPolicy = 'OnceEver' | 'AllowAfterCompletion';
export type JourneyTriggerType = 'SegmentMatched' | 'CampaignCompleted' | 'ContactCreated';
export type JourneyNodeType = 'Trigger' | 'SendEmail' | 'Delay' | 'Condition';
export type DelayDurationUnit = 'Seconds' | 'Minutes' | 'Hours' | 'Days';
export type JourneyConditionKind = 'Engagement' | 'SegmentOrAttribute';
export type JourneyEngagementOperator = 'HasOpened' | 'HasClickedAnyLink' | 'HasClickedSpecificLink';
export type JourneyEnrollmentStatus =
  | 'Active'
  | 'AwaitingEmailDispatch'
  | 'Waiting'
  | 'Processing'
  | 'Completed'
  | 'Exited'
  | 'Failed';

export interface JourneyNodeDefinition {
  id: string;
  type: JourneyNodeType;
  label?: string | null;
  nextNodeId?: string | null;
  triggerType?: JourneyTriggerType | null;
  segmentId?: string | null;
  campaignId?: string | null;
  enrollExistingContactsOnActivation?: boolean;
  durationValue?: number | null;
  durationUnit?: DelayDurationUnit | null;
  conditionKind?: JourneyConditionKind | null;
  sourceCampaignId?: string | null;
  engagementOperator?: JourneyEngagementOperator | null;
  linkId?: string | null;
  trueNodeId?: string | null;
  falseNodeId?: string | null;
}

export interface JourneyGraphDefinition {
  nodes: JourneyNodeDefinition[];
}

export interface JourneyResponse {
  id: string;
  tenantId: string;
  name: string;
  description?: string | null;
  status: JourneyStatus;
  reEnrollmentPolicy: ReEnrollmentPolicy;
  activeVersionNumber?: number | null;
  draftDefinition: JourneyGraphDefinition;
  publishedAt?: string | null;
  stoppedAt?: string | null;
  createdAt: string;
  lastModifiedAt?: string | null;
}

export interface JourneyListItem {
  id: string;
  name: string;
  description?: string | null;
  status: JourneyStatus;
  reEnrollmentPolicy: ReEnrollmentPolicy;
  activeVersionNumber?: number | null;
  triggerType?: JourneyTriggerType | null;
  totalEnrolled: number;
  activeCount: number;
  completedCount: number;
  publishedAt?: string | null;
  createdAt: string;
  lastModifiedAt?: string | null;
}

export interface CreateJourneyRequest {
  name: string;
  description?: string | null;
  reEnrollmentPolicy: ReEnrollmentPolicy;
  definition?: JourneyGraphDefinition;
}

export interface UpdateJourneyDraftRequest {
  name: string;
  description?: string | null;
  reEnrollmentPolicy: ReEnrollmentPolicy;
  definition: JourneyGraphDefinition;
}

export interface JourneyHistoryItem {
  journeyId: string;
  name: string;
  description?: string | null;
  status: JourneyStatus;
  reEnrollmentPolicy: ReEnrollmentPolicy;
  activeVersionNumber?: number | null;
  validFromUtc: string;
  validToUtc: string;
  publishedAt?: string | null;
  stoppedAt?: string | null;
}

export interface JourneyStepTimelineItem {
  nodeId: string;
  nodeType: JourneyNodeType;
  outcome: string;
  occurredAtUtc: string;
}

export interface JourneyEnrollmentItem {
  id: string;
  contactId: string;
  versionNumber: number;
  enrollmentNumber: number;
  currentNodeId: string;
  status: JourneyEnrollmentStatus;
  nextWakeAtUtc?: string | null;
  enrolledAtUtc: string;
  completedAtUtc?: string | null;
  exitReason: string;
  lastError?: string | null;
  steps: JourneyStepTimelineItem[];
}

export interface JourneyNodeMetricsItem {
  nodeId: string;
  entered: number;
  waiting: number;
  completed: number;
  conditionTrue: number;
  conditionFalse: number;
  failed: number;
}

export interface JourneyMetricsSnapshot {
  journeyId: string;
  totalEnrolled: number;
  activeCount: number;
  waitingCount: number;
  completedCount: number;
  exitedCount: number;
  failedCount: number;
  nodes: JourneyNodeMetricsItem[];
  generatedAtUtc: string;
}
