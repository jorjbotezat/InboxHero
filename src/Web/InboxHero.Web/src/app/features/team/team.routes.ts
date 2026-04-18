import { Routes } from '@angular/router';

export const TEAM_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/team-list.component').then(m => m.TeamListComponent)
  }
];
