export interface MembershipClaim {
  tid: string;
  roles: string[];
}

export interface UserContext {
  email: string | null;
  username: string | null;
  globalRoles: string[];
  memberships: MembershipClaim[];
}
