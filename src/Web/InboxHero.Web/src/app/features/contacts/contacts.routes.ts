import { Routes } from '@angular/router';

export const CONTACTS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/contact-list.component').then(m => m.ContactListComponent)
  },
  {
    path: ':id',
    loadComponent: () => import('./detail/contact-detail.component').then(m => m.ContactDetailComponent)
  }
];
