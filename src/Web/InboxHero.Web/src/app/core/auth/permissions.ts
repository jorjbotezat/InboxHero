export const Permissions = {
  Contacts: {
    View: 'Contacts.View',
    Manage: 'Contacts.Manage'
  },
  Campaigns: {
    View: 'Campaigns.View',
    Manage: 'Campaigns.Manage'
  },
  Templates: {
    View: 'Templates.View',
    Manage: 'Templates.Manage'
  },
  Segments: {
    View: 'Segments.View',
    Manage: 'Segments.Manage'
  },
  Analytics: {
    View: 'Analytics.View'
  },
  Tenant: {
    Manage: 'Tenant.Manage'
  },
  Platform: {
    Admin: 'Platform.Admin'
  }
} as const;
