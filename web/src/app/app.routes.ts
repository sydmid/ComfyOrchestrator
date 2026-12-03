import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'compose' },
  { path: 'compose', loadComponent: () => import('./pages/compose/compose.page').then(m => m.ComposePage) },
  { path: 'queue', loadComponent: () => import('./pages/queue/queue.page').then(m => m.QueuePage) },
  { path: 'gallery', loadComponent: () => import('./pages/gallery/gallery.page').then(m => m.GalleryPage) },
  { path: 'library', loadComponent: () => import('./pages/library/library.page').then(m => m.LibraryPage) },
  { path: 'templates', loadComponent: () => import('./pages/templates/templates.page').then(m => m.TemplatesPage) },
  { path: 'material-kits', loadComponent: () => import('./pages/material-kits/material-kits.page').then(m => m.MaterialKitsPage) },
  { path: 'reels', loadComponent: () => import('./pages/reels/reels.page').then(m => m.ReelsPage) },
  { path: 'reels/:id', loadComponent: () => import('./pages/reels/reels.page').then(m => m.ReelsPage) },
];
