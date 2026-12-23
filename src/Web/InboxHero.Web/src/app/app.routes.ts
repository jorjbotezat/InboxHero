import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';
import { tenantSelectorGuard } from './core/auth/tenant-selector.guard';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login/login.component').then(m => m.LoginComponent),
    title: 'Sign In - InboxHero'
  },
  {
    path: 'auth/callback',
    loadComponent: () => import('./features/auth/callback/auth-callback.component').then(m => m.AuthCallbackComponent),
    title: 'Signing In - InboxHero'
  },
  {
    path: 'auth/accept-invitation',
    loadComponent: () => import('./features/auth/accept-invitation/accept-invitation.component').then(m => m.AcceptInvitationComponent),
    title: 'Accept Invitation - InboxHero'
  },
  {
    path: 'unauthorized',
    loadComponent: () => import('./features/auth/unauthorized/unauthorized.component').then(m => m.UnauthorizedComponent),
    canActivate: [authGuard],
    title: 'Access Restricted - InboxHero'
  },
  {
    path: 'select-tenant',
    loadComponent: () => import('./features/auth/tenant-selector/tenant-selector.component').then(m => m.TenantSelectorComponent),
    canActivate: [authGuard],
    title: 'Select Workspace - InboxHero'
  },
  {
    path: '',
    redirectTo: 'dashboard',
    pathMatch: 'full'
  },
  {
    path: 'dashboard',
    loadComponent: () => import('./features/dashboard/dashboard.component').then(m => m.DashboardComponent),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Dashboard - InboxHero'
  },
  {
    path: 'contacts',
    loadChildren: () => import('./features/contacts/contacts.routes').then(m => m.CONTACTS_ROUTES),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Contacts - InboxHero'
  },
  {
    path: 'segments',
    loadChildren: () => import('./features/segments/segments.routes').then(m => m.SEGMENTS_ROUTES),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Segments - InboxHero'
  },
  {
    path: 'templates',
    loadChildren: () => import('./features/templates/templates.routes').then(m => m.TEMPLATES_ROUTES),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Templates - InboxHero'
  },
  {
    path: 'campaigns',
    loadChildren: () => import('./features/campaigns/campaigns.routes').then(m => m.CAMPAIGNS_ROUTES),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Campaigns - InboxHero'
  },
  {
    path: 'journeys',
    loadChildren: () => import('./features/journeys/journeys.routes').then(m => m.JOURNEYS_ROUTES),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Journeys - InboxHero'
  },
  {
    path: 'team',
    loadChildren: () => import('./features/team/team.routes').then(m => m.TEAM_ROUTES),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Team - InboxHero'
  },
  {
    path: 'settings',
    loadComponent: () => import('./features/settings/settings.component').then(m => m.SettingsComponent),
    canActivate: [authGuard, tenantSelectorGuard],
    title: 'Settings - InboxHero'
  },
  {
    path: '**',
    redirectTo: 'dashboard'
  }
];
