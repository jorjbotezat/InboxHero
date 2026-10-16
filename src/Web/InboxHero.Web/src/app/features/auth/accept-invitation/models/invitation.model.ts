export interface InvitationPreviewResponse {
  tenantName: string;
  inviteeEmail: string;
  roles: string[];
  expiresAt: string;
  requiresPasswordSetup: boolean;
}

export interface StartHostedPasswordSetupRequest {
  token: string;
}

export interface StartHostedPasswordSetupResponse {
  message: string;
  expiresAt: string;
}

export interface AcceptInvitationRequest {
  token?: string | null;
  completionToken?: string | null;
}

export interface AcceptInvitationResponse {
  tenantId: string;
  roles: string[];
}
