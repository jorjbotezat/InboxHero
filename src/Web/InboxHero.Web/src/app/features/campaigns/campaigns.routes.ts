import { Routes } from '@angular/router';

export const CAMPAIGNS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/campaign-list.component').then(m => m.CampaignListComponent)
  }
];
