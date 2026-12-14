import { ChangeDetectionStrategy, Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Asset } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';

@Component({
  selector: 'app-library-page',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="library-page">
      <div class="toolbar card">
        <div class="filters">
          <h2>Asset Library</h2>
          <select class="input sm-input" aria-label="Filter by media type" [ngModel]="mediaFilter()" (ngModelChange)="setFilter($event)">
            <option value="">All Types</option>
            <option value="Image">Images</option>
            <option value="Video">Videos</option>
            <option value="Audio">Audio</option>
          </select>
          <input class="input sm-input" type="search" placeholder="Search assets..." [ngModel]="search()" (ngModelChange)="onSearch($event)" />
        </div>
        <label class="btn primary">
          Upload Files
          <input type="file" hidden multiple (change)="onFileSelected($event)" data-testid="library-upload-input" />
        </label>
      </div>

      <div
        class="dropzone card"
        (dragover)="$event.preventDefault()"
        (drop)="onDrop($event)">
        Drag & drop images, videos, or audio files anywhere here to add to your reusable library
      </div>

      <div class="grid" data-testid="asset-grid">
        @for (a of assets(); track a.id) {
          <div class="asset-tile card">
            <div class="thumb-wrap">
              @if (a.thumbUrl) {
                <img [src]="a.thumbUrl" [alt]="a.originalFileName" />
              } @else {
                <div class="placeholder">{{ a.mediaType }}</div>
              }
            </div>
            <div class="tile-meta">
              <div class="title" [title]="a.originalFileName">{{ a.originalFileName }}</div>
              <div class="muted">
                {{ a.mediaType }}
                @if (a.width && a.height) { · {{ a.width }}×{{ a.height }} }
                @if (a.durationMs) { · {{ (a.durationMs / 1000).toFixed(1) }}s }
              </div>
              <button type="button" class="btn sm danger" (click)="remove(a.id)">Delete</button>
            </div>
          </div>
        }
      </div>
    </div>
  `,
  styles: [`
    .library-page { display: flex; flex-direction: column; gap: 14px; }
    .toolbar { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .filters { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    h2 { margin: 0; font-size: 16px; }
    .sm-input { width: 170px; }
    .dropzone { text-align: center; border-style: dashed; color: var(--muted); padding: 18px; }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: 12px; }
    .asset-tile { padding: 10px; display: flex; flex-direction: column; gap: 8px; }
    .thumb-wrap { height: 140px; border-radius: 8px; overflow: hidden; background: var(--bg); display: grid; place-items: center; }
    .thumb-wrap img { width: 100%; height: 100%; object-fit: cover; }
    .placeholder { color: var(--muted); font-weight: 600; }
    .title { font-size: 13px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .muted { font-size: 11px; color: var(--muted); margin-bottom: 6px; }
  `],
})
export class LibraryPage implements OnInit, OnDestroy {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private searchTimer?: ReturnType<typeof setTimeout>;
  readonly assets = signal<Asset[]>([]);
  readonly mediaFilter = signal('');
  readonly search = signal('');

  ngOnInit(): void {
    this.load();
  }

  ngOnDestroy(): void {
    if (this.searchTimer) clearTimeout(this.searchTimer);
  }

  load(): void {
    this.api.getAssets(this.mediaFilter() || undefined, this.search() || undefined).subscribe({
      next: res => this.assets.set(res.items),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to load assets')),
    });
  }

  setFilter(v: string): void {
    this.mediaFilter.set(v);
    this.load();
  }

  onSearch(v: string): void {
    this.search.set(v);
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.load(), 250);
  }

  onFileSelected(ev: Event): void {
    const input = ev.target as HTMLInputElement;
    if (!input.files) return;
    for (const f of Array.from(input.files)) {
      this.api.uploadAsset(f).subscribe({
        next: () => {
          this.fb.ok(`Uploaded ${f.name}`);
          this.load();
        },
        error: e => this.fb.error(this.fb.extractError(e, `Failed to upload ${f.name}`)),
      });
    }
    input.value = '';
  }

  onDrop(ev: DragEvent): void {
    ev.preventDefault();
    if (!ev.dataTransfer?.files) return;
    for (const f of Array.from(ev.dataTransfer.files)) {
      this.api.uploadAsset(f).subscribe({
        next: () => {
          this.fb.ok(`Uploaded ${f.name}`);
          this.load();
        },
        error: e => this.fb.error(this.fb.extractError(e, `Failed to upload ${f.name}`)),
      });
    }
  }

  async remove(id: string): Promise<void> {
    const asset = this.assets().find(a => a.id === id);
    const ok = await this.fb.confirm({
      title: 'Delete Asset?',
      message: `Permanently delete "${asset?.originalFileName ?? 'this asset'}" from the library?`,
      confirmLabel: 'Delete',
      danger: true,
    });
    if (!ok) return;
    this.api.deleteAsset(id).subscribe({
      next: () => {
        this.fb.ok('Asset deleted');
        this.load();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete asset')),
    });
  }
}
