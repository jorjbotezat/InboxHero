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

export type FieldType = 'Text' | 'Number' | 'Date' | 'Boolean' | 'Url';

export interface FieldDefinition {
  name: string;
  type: FieldType;
  isRequired: boolean;
  validationRegex?: string;
  errorMessage?: string;
}

export interface ContactSchema {
  id: string;
  tenantId: string;
  fieldDefinitions: FieldDefinition[];
  createdAt: string;
  lastModifiedAt?: string;
}

export interface UpsertContactSchemaRequest {
  fieldDefinitions: FieldDefinitionRequest[];
}

export interface FieldDefinitionRequest {
  name: string;
  type: FieldType;
  isRequired: boolean;
  validationRegex?: string;
  errorMessage?: string;
}
