export interface TeamMember {
  id: string;
  tenantId: string;
  userId: string;
  userEmail: string;
  roles: string[];
}

export interface TeamInvitation {
  id: string;
  tenantId: string;
  inviteeEmail: string;
  roles: string[];
  expiresAt: string;
  status: string;
}

export interface GetMembersResponse {
  members: TeamMember[];
  invitations: TeamInvitation[];
}

export interface InviteMemberRequest {
  inviteeEmail: string;
  roles: string[];
}

export interface UpdateMemberRolesRequest {
  roles: string[];
}

export interface UpdateMemberRolesResponse {
  tenantId: string;
  userId: string;
  roles: string[];
}
