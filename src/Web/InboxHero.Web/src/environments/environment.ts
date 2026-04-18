export const environment = {
  production: false,
  apiUrl: 'http://localhost:5000/api',
  keycloakUrl: 'http://localhost:18080',
  // Default tenant ID injected for PlatformAdmin users who have no tenant membership.
  // Must match the demo tenant configured in Keycloak realm-export.json.
  platformAdminTenantId: '08fa3a83-ceec-411c-90f8-fff7b98f27af',
  // Public Unlayer project ID — not a secret. Required by angular-email-editor
  // to associate the visual editor instance with the InboxHero Unlayer project.
  unlayerProjectId: 285308
};
