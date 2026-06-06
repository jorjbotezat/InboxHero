import { Routes } from '@angular/router';

export const AUTOMATIONS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/automation-list.component').then(m => m.AutomationListComponent)
  },
  {
    path: 'new',
    loadComponent: () => import('./form/automation-form.component').then(m => m.AutomationFormComponent)
  },
  {
    path: ':id/edit',
    loadComponent: () => import('./form/automation-form.component').then(m => m.AutomationFormComponent)
  }
];
