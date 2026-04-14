export interface TeamMember {
  id: string;
  tenantId: string;
  userId: string;
  userEmail: string;
  roles: string[];
}

export interface InviteMemberRequest {
  inviteeEmail: string;
  roles: string[];
}
