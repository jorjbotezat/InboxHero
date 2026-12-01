import { Observable } from 'rxjs';

export type ExportJobStatus = 'Queued' | 'Processing' | 'Completed' | 'Failed' | 'Expired';

export interface StartExportResponse {
  jobId: string;
}

export interface ExportJobSnapshot {
  jobId: string;
  tenantId: string;
  status: ExportJobStatus;
  processedRows: number;
  totalRows: number | null;
  fileName: string | null;
  contentType: string | null;
  fileSizeBytes: number | null;
  errorMessage: string | null;
  createdAt: string;
  completedAt: string | null;
  expiresAt: string | null;
  downloadUrl: string | null;
}

export interface StartExportOptions {
  startUrl: string;
  streamUrlForJob: (jobId: string) => string;
  title: string;
}

export interface ExportProgressDialogData {
  title: string;
  stream$: Observable<ExportJobSnapshot>;
  onDownload: (snapshot: ExportJobSnapshot) => void;
}

export function isTerminalExportStatus(status: ExportJobStatus): boolean {
  return status === 'Completed' || status === 'Failed' || status === 'Expired';
}
