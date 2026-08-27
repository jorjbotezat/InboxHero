export type AssignableTenantRole =
  | 'CampaignManager'
  | 'TemplateDesigner'
  | 'ContactManager'
  | 'Analyst'
  | 'TenantOwner';

export type TeamMemberStatus = 'Active' | 'Pending';

export interface TeamMember {
  id: string;
  tenantId: string;
  userId: string | null;
  userEmail: string;
  roles: AssignableTenantRole[];
  status: TeamMemberStatus;
  invitationExpiresAt: string | null;
}

export interface InviteMemberRequest {
  inviteeEmail: string;
  roles: AssignableTenantRole[];
}

export interface UpdateMemberRolesRequest {
  roles: AssignableTenantRole[];
}
