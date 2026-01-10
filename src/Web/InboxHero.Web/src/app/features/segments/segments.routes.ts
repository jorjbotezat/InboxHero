import { Routes } from '@angular/router';

export const SEGMENTS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/segment-list.component').then(m => m.SegmentListComponent)
  }
];
