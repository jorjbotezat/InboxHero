export interface EmailTemplate {
  id: string;
  tenantId: string;
  name: string;
  description?: string;
  subject?: string;
  isDraft: boolean;
  isDeleted: boolean;
  isVisualTemplate: boolean;
  hasContent: boolean;
  designJsonBlobPath?: string;
  thumbnailUrl?: string | null;
  publishedAt?: string;
  createdAt: string;
  lastModifiedAt?: string;
}

export interface CreateTemplateRequest {
  name: string;
  subject?: string;
  description?: string;
  isVisualTemplate?: boolean;
  isDraft?: boolean;
}

export interface UpdateTemplateRequest {
  name: string;
  subject?: string;
  description?: string;
}

export interface TemplateContent {
  html: string;
  designJson?: string;
}

export interface TenantImage {
  id: string;
  url: string;
  fileName: string;
  sizeBytes: number;
  uploadedAt: string;
}

export interface CatalogTemplate {
  id: string;
  slug: string;
  name: string;
  category: string;
  subject?: string;
  description?: string;
  htmlBlobPath: string;
  designJsonBlobPath: string;
  hasContent: boolean;
  isActive: boolean;
  createdAt: string;
  lastModifiedAt?: string;
}

export interface CreateCatalogTemplateRequest {
  slug: string;
  name: string;
  category: string;
  subject?: string;
  description?: string;
}

export interface UpdateCatalogTemplateRequest {
  name: string;
  category: string;
  subject?: string;
  description?: string;
}

export interface CatalogTemplateContent {
  html: string;
  designJson?: string;
}
