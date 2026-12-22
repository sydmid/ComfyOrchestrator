import { ChangeDetectionStrategy, Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Asset, DescriptorBinding, WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { LibraryPreviewModalComponent } from './library-preview-modal.component';
import { TemplatePickerModalComponent } from './template-picker-modal.component';

@Component({
  selector: 'app-library-page',
  standalone: true,
  imports: [FormsModule, LibraryPreviewModalComponent, TemplatePickerModalComponent],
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

      @if (capturedBanner(); as cap) {
        <div class="capture-banner card" data-testid="capture-success-banner">
          <span>Saved frame <strong>{{ cap.originalFileName }}</strong> to Library</span>
          <div class="banner-actions">
            <button type="button" class="btn sm" data-testid="capture-view-image-btn" (click)="openPreview(cap)">View Image</button>
            <button type="button" class="btn sm" (click)="openInNodeEditor(cap)">Node Editor →</button>
            <button type="button" class="btn sm primary" data-testid="capture-use-template-btn" (click)="openTemplatePicker(cap)">Use in Template →</button>
            <button type="button" class="btn sm" (click)="capturedBanner.set(null)" aria-label="Dismiss">✕</button>
          </div>
        </div>
      }

      <div
        class="dropzone card"
        (dragover)="$event.preventDefault()"
        (drop)="onDrop($event)">
        Drag &amp; drop images, videos, or audio files anywhere here to add to your reusable library
      </div>

      <div class="grid" data-testid="asset-grid">
        @for (a of assets(); track a.id) {
          <div
            class="asset-tile card"
            [attr.data-testid]="'asset-card-' + a.id"
            (click)="openPreview(a)">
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
              <div class="tile-actions">
                <button
                  type="button"
                  class="btn sm"
                  data-testid="asset-use-template-btn"
                  (click)="$event.stopPropagation(); openTemplatePicker(a)">
                  Use in Template
                </button>
                <button
                  type="button"
                  class="btn sm"
                  [attr.data-testid]="'library-open-node-editor-' + a.id"
                  (click)="$event.stopPropagation(); openInNodeEditor(a)">
                  Node Editor
                </button>
                <button
                  type="button"
                  class="btn sm danger"
                  (click)="$event.stopPropagation(); remove(a.id)">
                  Delete
                </button>
              </div>
            </div>
          </div>
        }
      </div>

      <app-library-preview-modal
        [asset]="previewAsset()"
        [capturing]="capturing()"
        [lastCaptured]="capturedBanner()"
        (closed)="previewAsset.set(null)"
        (captureFrame)="onCaptureFrame($event)"
        (viewCaptured)="openPreview($event)"
        (useInTemplate)="openTemplatePicker($event)"
        (openInNodeEditor)="openInNodeEditor($event)"
        (deleteAsset)="remove($event.id)">
      </app-library-preview-modal>

      <app-template-picker-modal
        [asset]="pickerAsset()"
        [templates]="activeTemplates()"
        (closed)="pickerAsset.set(null)"
        (selectSlot)="onSelectTemplateSlot($event)">
      </app-template-picker-modal>
    </div>
  `,
  styles: [`
    .library-page { display: flex; flex-direction: column; gap: 14px; }
    .toolbar { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .filters { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    h2 { margin: 0; font-size: 16px; }
    .sm-input { width: 170px; }
    .dropzone { text-align: center; border-style: dashed; color: var(--muted); padding: 18px; }
    .capture-banner {
      display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap;
      border-color: var(--accent, #5ea1ff);
    }
    .banner-actions { display: flex; align-items: center; gap: 8px; }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(210px, 1fr)); gap: 12px; }
    .asset-tile { padding: 10px; display: flex; flex-direction: column; gap: 8px; cursor: pointer; transition: border-color 0.15s; }
    .asset-tile:hover { border-color: var(--accent, #5ea1ff); }
    .thumb-wrap { height: 140px; border-radius: 8px; overflow: hidden; background: var(--bg); display: grid; place-items: center; }
    .thumb-wrap img { width: 100%; height: 100%; object-fit: contain; }
    .placeholder { color: var(--muted); font-weight: 600; }
    .title { font-size: 13px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .muted { font-size: 11px; color: var(--muted); margin-bottom: 6px; }
    .tile-actions { display: flex; gap: 6px; flex-wrap: wrap; }
  `],
})
export class LibraryPage implements OnInit, OnDestroy {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly router = inject(Router);
  private searchTimer?: ReturnType<typeof setTimeout>;

  readonly assets = signal<Asset[]>([]);
  readonly activeTemplates = signal<WorkflowTemplate[]>([]);
  readonly mediaFilter = signal('');
  readonly search = signal('');

  readonly previewAsset = signal<Asset | null>(null);
  readonly pickerAsset = signal<Asset | null>(null);
  readonly capturing = signal(false);
  readonly capturedBanner = signal<Asset | null>(null);

  ngOnInit(): void {
    this.load();
    this.loadTemplates();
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

  loadTemplates(): void {
    this.api.getTemplates(true).subscribe({
      next: list => this.activeTemplates.set(list),
      error: () => { /* non-blocking */ },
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

  openPreview(asset: Asset): void {
    this.previewAsset.set(asset);
  }

  openInNodeEditor(asset: Asset): void {
    this.previewAsset.set(null);
    this.router.navigate(['/node-editor'], { queryParams: { sourceAssetId: asset.id } });
  }

  openTemplatePicker(asset: Asset): void {
    if (this.activeTemplates().length === 0) {
      this.loadTemplates();
    }
    this.pickerAsset.set(asset);
  }

  onCaptureFrame(ev: { asset: Asset; atMs: number }): void {
    this.capturing.set(true);
    this.api.captureAssetFrame(ev.asset.id, ev.atMs).subscribe({
      next: captured => {
        this.capturing.set(false);
        this.capturedBanner.set(captured);
        this.fb.ok(`Captured frame: ${captured.originalFileName}`);
        this.load();
      },
      error: e => {
        this.capturing.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to capture frame'));
      },
    });
  }

  onSelectTemplateSlot(ev: { template: WorkflowTemplate; slot: DescriptorBinding; asset: Asset }): void {
    this.pickerAsset.set(null);
    this.previewAsset.set(null);
    const queryParams: Record<string, string> = {
      templateId: ev.template.id,
      bindSlot: ev.slot.name,
      assetId: ev.asset.id,
    };
    if (ev.asset.sceneBoardId) queryParams['sceneBoardId'] = ev.asset.sceneBoardId;
    if (ev.asset.shotCode) queryParams['shotCode'] = ev.asset.shotCode;
    if (ev.asset.lookbookSubjectId) queryParams['lookbookSubjectId'] = ev.asset.lookbookSubjectId;
    void this.router.navigate(['/compose'], { queryParams });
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
        if (this.previewAsset()?.id === id) this.previewAsset.set(null);
        if (this.capturedBanner()?.id === id) this.capturedBanner.set(null);
        this.fb.ok('Asset deleted');
        this.load();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete asset')),
    });
  }
}
