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

export type CsvTargetFieldKind = 'StandardField' | 'ExistingCustomField' | 'NewCustomField' | 'Ignore';

export type DuplicateHandlingMode = 'AskPerContact' | 'SkipAll' | 'MergeAll' | 'ReplaceAll';

export type CsvConflictResolutionAction = 'Skip' | 'Merge' | 'Replace';

export interface CsvColumnMappingItem {
  csvHeader: string;
  sampleValue?: string | null;
  targetKind: CsvTargetFieldKind;
  targetFieldName?: string | null;
  suggestedFieldType?: ContactFieldType | null;
  confidence: number;
  reasoning?: string | null;
}

export interface AnalyzeCsvImportResponse {
  fileName: string;
  totalRows: number;
  headers: string[];
  sampleRows: Record<string, string>[];
  proposedMappings: CsvColumnMappingItem[];
  existingCustomFields: CustomFieldDefinition[];
}

export interface StageCsvImportRequest {
  duplicateHandlingMode: DuplicateHandlingMode;
  mappings: CsvColumnMappingItem[];
  createMissingCustomFields: boolean;
}

export interface CsvImportJobResponse {
  jobId: string;
  tenantId: string;
  fileName: string;
  status: string;
  duplicateHandlingMode: DuplicateHandlingMode;
  totalRows: number;
  processedRows: number;
  createdCount: number;
  updatedCount: number;
  skippedCount: number;
  conflictCount: number;
  failedCount: number;
  createdAt: string;
  completedAt?: string | null;
  errorMessage?: string | null;
}

export interface CsvImportProgressResponse {
  jobId: string;
  tenantId: string;
  status: string;
  totalRows: number;
  processedRows: number;
  createdCount: number;
  updatedCount: number;
  skippedCount: number;
  conflictCount: number;
  failedCount: number;
  updatedAt: string;
  errorMessage?: string | null;
}

export interface ContactFieldSnapshotItem {
  email: string;
  firstName?: string | null;
  lastName?: string | null;
  phoneNumber?: string | null;
  company?: string | null;
  jobTitle?: string | null;
  customFields: Record<string, string>;
}

export interface CsvImportConflictRowItem {
  rowNumber: number;
  email: string;
  existingContactId?: string | null;
  existingContact?: ContactFieldSnapshotItem | null;
  incomingContact: ContactFieldSnapshotItem;
}

export interface CsvImportConflictsResponse {
  jobId: string;
  totalConflicts: number;
  page: number;
  pageSize: number;
  conflicts: CsvImportConflictRowItem[];
}

export interface CsvConflictDecisionItem {
  rowNumber: number;
  action: CsvConflictResolutionAction;
}

export interface ResolveCsvImportConflictsRequest {
  decisions: CsvConflictDecisionItem[];
  applyToAllAction?: CsvConflictResolutionAction | null;
}
