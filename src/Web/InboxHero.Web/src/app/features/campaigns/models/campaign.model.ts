export interface Campaign {
  id: string;
  tenantId: string;
  name: string;
  templateId: string;
  segmentId: string;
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
  segmentId: string;
  fromName: string;
  fromEmail: string;
  subject: string;
}

export interface ScheduleCampaignRequest {
  scheduledAt: string;
}
