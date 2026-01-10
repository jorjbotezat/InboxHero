export interface EmailTemplate {
  id: string;
  tenantId: string;
  name: string;
  description?: string;
  subject?: string;
  isDraft: boolean;
  isDeleted: boolean;
  publishedAt?: string;
  createdAt: string;
  lastModifiedAt?: string;
}

export interface CreateTemplateRequest {
  name: string;
  subject?: string;
  description?: string;
  isBeeFreeTemplate?: boolean;
  isDraft?: boolean;
}

export interface UpdateTemplateRequest {
  name: string;
  subject?: string;
  description?: string;
}
