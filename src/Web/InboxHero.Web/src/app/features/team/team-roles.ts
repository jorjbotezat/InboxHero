export interface RoleOption {
  value: string;
  label: string;
}

export const ROLE_OPTIONS: RoleOption[] = [
  { value: 'CampaignManager', label: 'Campaign Manager' },
  { value: 'TemplateDesigner', label: 'Template Designer' },
  { value: 'ContactManager', label: 'Contact Manager' },
  { value: 'Analyst', label: 'Analyst' },
  { value: 'TenantOwner', label: 'Tenant Owner' }
];
