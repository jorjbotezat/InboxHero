namespace InboxHero.Shared.Auth;

public sealed record MembershipClaim(string Tid, string[]? Roles);
