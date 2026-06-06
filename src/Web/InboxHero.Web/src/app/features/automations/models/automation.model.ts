export type JourneyStatus = 'Draft' | 'Active' | 'Paused';

export interface AutomationJourney {
  id: string;
  tenantId: string;
  name: string;
  status: JourneyStatus;
  segmentId: string;
  templateId: string;
  fromName: string;
  fromEmail: string;
  subject: string;
  createdAt: string;
  lastModifiedAt?: string;
}

export interface CreateAutomationJourneyRequest {
  name: string;
  segmentId: string;
  templateId: string;
  fromName: string;
  fromEmail: string;
  subject: string;
}

export interface UpdateAutomationJourneyRequest {
  name: string;
  segmentId: string;
  templateId: string;
  fromName: string;
  fromEmail: string;
  subject: string;
}
