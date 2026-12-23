export type CampaignKind = 'Broadcast' | 'JourneyStep';

export interface Campaign {
  id: string;
  tenantId: string;
  name: string;
  templateId: string;
  segmentId?: string | null;
  kind?: CampaignKind;
  journeyId?: string | null;
  fromName: string;
  fromEmail: string;
  subject: string;
  status: CampaignStatus;
  scheduledAt?: string;
  completedAt?: string;
  totalRecipients: number;
  emailsSent: number;
  emailsFailed: number;
  createdAt: string;
  lastModifiedAt?: string;
}

export type CampaignStatus = 'Draft' | 'Scheduled' | 'Running' | 'Paused' | 'Completed' | 'Cancelled';

export interface CreateCampaignRequest {
  name: string;
  templateId: string;
  segmentId?: string | null;
  fromName: string;
  fromEmail: string;
  subject: string;
  kind?: CampaignKind;
  journeyId?: string | null;
}

export interface ScheduleCampaignRequest {
  scheduledAt: string;
}
