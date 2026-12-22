import { Routes } from '@angular/router';
import { unsavedChangesGuard } from './core/dirty-guard';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'compose' },
  { path: 'compose', loadComponent: () => import('./pages/compose/compose.page').then(m => m.ComposePage) },
  { path: 'queue', loadComponent: () => import('./pages/queue/queue.page').then(m => m.QueuePage) },
  {
    path: 'gallery',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./pages/gallery/gallery.page').then(m => m.GalleryPage),
  },
  { path: 'library', loadComponent: () => import('./pages/library/library.page').then(m => m.LibraryPage) },
  { path: 'node-editor', loadComponent: () => import('./pages/node-editor/node-editor.page').then(m => m.NodeEditorPage) },
  { path: 'node-editor/:id', loadComponent: () => import('./pages/node-editor/node-editor.page').then(m => m.NodeEditorPage) },
  { path: 'templates', loadComponent: () => import('./pages/templates/templates.page').then(m => m.TemplatesPage) },
  { path: 'taxonomies', loadComponent: () => import('./pages/taxonomies/taxonomies.page').then(m => m.TaxonomiesPage) },
  { path: 'material-kits', loadComponent: () => import('./pages/material-kits/material-kits.page').then(m => m.MaterialKitsPage) },
  {
    path: 'reels',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./pages/reels/reels.page').then(m => m.ReelsPage),
  },
  {
    path: 'reels/:id',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./pages/reels/reels.page').then(m => m.ReelsPage),
  },
  { path: 'scene-boards', loadComponent: () => import('./pages/scene-boards/scene-boards.page').then(m => m.SceneBoardsPage) },
  { path: 'scene-boards/:id', loadComponent: () => import('./pages/scene-boards/scene-boards.page').then(m => m.SceneBoardsPage) },
  {
    path: 'sequences',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./pages/sequences/sequences.page').then(m => m.SequencesPage),
  },
  {
    path: 'sequences/:id',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./pages/sequences/sequences.page').then(m => m.SequencesPage),
  },
];
