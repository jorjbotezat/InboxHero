import { Routes } from '@angular/router';

export const JOURNEYS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/journey-list.component').then(m => m.JourneyListComponent),
    title: 'Journeys - InboxHero'
  },
  {
    path: 'new',
    loadComponent: () => import('./builder/journey-builder.component').then(m => m.JourneyBuilderComponent),
    title: 'New Journey - InboxHero'
  },
  {
    path: ':id',
    loadComponent: () => import('./builder/journey-builder.component').then(m => m.JourneyBuilderComponent),
    title: 'Journey Builder - InboxHero'
  }
];
