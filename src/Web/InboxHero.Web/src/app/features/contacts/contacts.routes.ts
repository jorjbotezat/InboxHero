import { Routes } from '@angular/router';

export const CONTACTS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/contact-list.component').then(m => m.ContactListComponent)
  },
  {
    path: 'import',
    loadComponent: () => import('./import/import-wizard.component').then(m => m.ImportWizardComponent)
  }
];
