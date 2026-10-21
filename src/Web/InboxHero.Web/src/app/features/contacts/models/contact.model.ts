export type ContactFieldType = 'String' | 'Number' | 'Date' | 'Boolean';

export interface CustomFieldDefinition {
  name: string;
  displayName: string;
  type: ContactFieldType;
  isRequired: boolean;
  validationRegex?: string;
  errorMessage?: string;
}

export interface ContactSchema {
  id: string;
  tenantId: string;
  fields: CustomFieldDefinition[];
}

export interface UpsertContactSchemaRequest {
  fields: CustomFieldDefinition[];
}

export interface Contact {
  id: string;
  tenantId: string;
  email: string;
  firstName?: string;
  lastName?: string;
  phoneNumber?: string;
  company?: string;
  jobTitle?: string;
  customFields?: Record<string, string>;
  createdAt: string;
  lastModifiedAt?: string;
}

export interface CreateContactRequest {
  email: string;
  firstName?: string;
  lastName?: string;
  phoneNumber?: string;
  company?: string;
  jobTitle?: string;
  customFields?: Record<string, string>;
}

export interface UpdateContactRequest {
  firstName?: string;
  lastName?: string;
  phoneNumber?: string;
  company?: string;
  jobTitle?: string;
  customFields?: Record<string, string>;
}
