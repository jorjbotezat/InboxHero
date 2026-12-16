namespace InboxHero.TenantManagementService.Serialization;

/// <summary>
/// Source-generated JSON context for TenantManagementService HTTP request and response contracts.
/// </summary>
[JsonSerializable(typeof(TenantSummary))]
[JsonSerializable(typeof(IReadOnlyList<TenantSummary>))]
[JsonSerializable(typeof(AcceptInvitationRequest))]
[JsonSerializable(typeof(AcceptInvitationResponse))]
[JsonSerializable(typeof(CreateInvitationRequest))]
[JsonSerializable(typeof(CreateInvitationResponse))]
[JsonSerializable(typeof(InvitationPreviewResponse))]
[JsonSerializable(typeof(StartHostedPasswordSetupRequest))]
[JsonSerializable(typeof(StartHostedPasswordSetupResponse))]
[JsonSerializable(typeof(GetMembersResponse))]
[JsonSerializable(typeof(TenantMemberResponse))]
[JsonSerializable(typeof(IReadOnlyList<TenantMemberResponse>))]
[JsonSerializable(typeof(TenantInvitationResponse))]
[JsonSerializable(typeof(IReadOnlyList<TenantInvitationResponse>))]
[JsonSerializable(typeof(UpdateMemberRolesRequest))]
[JsonSerializable(typeof(UpdateMemberRolesResponse))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class TenantManagementJsonContext : JsonSerializerContext;
