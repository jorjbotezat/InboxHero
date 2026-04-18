export const environment = {
  production: true,
  apiUrl: '/api',
  keycloakUrl: 'https://keycloak.inboxhero.com', // Production Keycloak URL
  // Platform tenant ID used as the X-Tenant-Id fallback for PlatformAdmin users,
  // who have no tenant membership but still need to call tenant-scoped APIs.
  // Must match the platform tenant configured in the production Keycloak realm.
  platformAdminTenantId: '08fa3a83-ceec-411c-90f8-fff7b98f27af',
  // Public Unlayer project ID — not a secret. Required by angular-email-editor
  // to associate the visual editor instance with the InboxHero Unlayer project.
  unlayerProjectId: 285308
};
