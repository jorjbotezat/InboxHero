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

export type FieldType = 'Text' | 'Integer' | 'Double' | 'Date' | 'Boolean' | 'Url';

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

export type DuplicateStrategy = 'Update' | 'Skip';

export type ImportJobStatus = 'Uploaded' | 'Processing' | 'Completed' | 'Failed';

export interface ImportJobResponse {
  id: string;
  tenantId: string;
  fileName: string;
  status: ImportJobStatus;
  duplicateStrategy: DuplicateStrategy;
  totalRows: number;
  processedRows: number;
  skippedRows: number;
  errorCount: number;
  hasErrors: boolean;
  createdAt: string;
}

export interface UploadImportFileResponse {
  jobId: string;
  headers: string[];
}

export interface StartImportRequest {
  jobId: string;
  columnMappings: Record<string, string>;
  duplicateStrategy: DuplicateStrategy;
}

// Standard contact field names that can be mapped
export const CONTACT_STANDARD_FIELDS = [
  { value: 'Email', label: 'Email *', required: true },
  { value: 'FirstName', label: 'First Name' },
  { value: 'LastName', label: 'Last Name' },
  { value: 'PhoneNumber', label: 'Phone Number' },
  { value: 'Company', label: 'Company' },
  { value: 'JobTitle', label: 'Job Title' },
];
