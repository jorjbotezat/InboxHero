import { Routes } from '@angular/router';

export const TEMPLATES_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/template-list.component').then(m => m.TemplateListComponent)
  },
  {
    path: ':id/content',
    loadComponent: () => import('./content/template-content.component').then(m => m.TemplateContentComponent)
  }
];
