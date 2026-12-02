import { ChangeDetectionStrategy, Component } from '@angular/core';

@Component({
  selector: 'app-gallery-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="card"><h2>Gallery</h2><p>Clip gallery & triage (M4).</p></div>`,
})
export class GalleryPage {}
