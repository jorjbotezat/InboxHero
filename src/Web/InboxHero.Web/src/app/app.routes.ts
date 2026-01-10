import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    redirectTo: 'dashboard',
    pathMatch: 'full'
  },
  {
    path: 'dashboard',
    loadComponent: () => import('./features/dashboard/dashboard.component').then(m => m.DashboardComponent),
    title: 'Dashboard - InboxHero'
  },
  {
    path: 'contacts',
    loadChildren: () => import('./features/contacts/contacts.routes').then(m => m.CONTACTS_ROUTES),
    title: 'Contacts - InboxHero'
  },
  {
    path: 'segments',
    loadChildren: () => import('./features/segments/segments.routes').then(m => m.SEGMENTS_ROUTES),
    title: 'Segments - InboxHero'
  },
  {
    path: 'templates',
    loadChildren: () => import('./features/templates/templates.routes').then(m => m.TEMPLATES_ROUTES),
    title: 'Templates - InboxHero'
  },
  {
    path: 'campaigns',
    loadChildren: () => import('./features/campaigns/campaigns.routes').then(m => m.CAMPAIGNS_ROUTES),
    title: 'Campaigns - InboxHero'
  },
  {
    path: 'settings',
    loadComponent: () => import('./features/settings/settings.component').then(m => m.SettingsComponent),
    title: 'Settings - InboxHero'
  },
  {
    path: '**',
    redirectTo: 'dashboard'
  }
];
