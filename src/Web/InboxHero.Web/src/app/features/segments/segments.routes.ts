import { Routes } from '@angular/router';

export const SEGMENTS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/segment-list.component').then(m => m.SegmentListComponent)
  },
  {
    path: ':id/contacts',
    loadComponent: () => import('./contacts/segment-contacts.component').then(m => m.SegmentContactsComponent),
    title: 'Segment Contacts - InboxHero'
  }
];
