import { Routes } from '@angular/router';

export const TEMPLATES_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./list/template-list.component').then(m => m.TemplateListComponent)
  },
  {
    path: 'catalog',
    loadComponent: () => import('./catalog/template-catalog.component').then(m => m.TemplateCatalogComponent)
  },
  {
    path: 'catalog/:id/editor',
    loadComponent: () => import('./catalog-editor/catalog-unlayer-editor.component').then(m => m.CatalogUnlayerEditorComponent)
  },
  {
    path: ':id/content',
    loadComponent: () => import('./content/template-content.component').then(m => m.TemplateContentComponent)
  },
  {
    path: ':id/editor',
    loadComponent: () => import('./editor/unlayer-editor.component').then(m => m.UnlayerEditorComponent)
  }
];
