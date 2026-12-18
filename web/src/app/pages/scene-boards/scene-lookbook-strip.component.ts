import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Asset, LookbookKind, LookbookSubject } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { TaxonomyStoreService } from '../../core/taxonomy-store.service';

@Component({
  selector: 'app-scene-lookbook-strip',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card">
      <div class="head-row">
        <div class="title-row">
          <h3>Lookbook Subjects</h3>
          <span class="badge">{{ lookbooks().length }}</span>
        </div>
        <div class="head-actions">
          <button
            type="button"
            class="btn sm"
            data-testid="lb-reuse-toggle"
            (click)="toggleReusePopover()">
            {{ reuseOpen() ? 'Close Reuse' : 'Reuse from Scene' }}
          </button>
        </div>
      </div>

      @if (reuseOpen()) {
        <div class="reuse-box" data-testid="lb-reuse-panel">
          <div class="reuse-head">
            <span class="muted">Clone a recurring character, location, or lighting rig into this scene:</span>
            <button type="button" class="btn sm" (click)="reuseOpen.set(false)">✕</button>
          </div>
          @if (reusableLookbooks().length === 0) {
            <p class="muted">No lookbooks found in other scenes yet.</p>
          } @else {
            <div class="reuse-list">
              @for (item of reusableLookbooks(); track item.id) {
                <button type="button" class="reuse-item" (click)="cloneLookbook(item)">
                  @if (item.primaryReferenceThumbUrl) {
                    <img [src]="item.primaryReferenceThumbUrl" [alt]="item.name" />
                  }
                  <div class="reuse-meta">
                    <span class="badge accent">{{ item.kind }}</span>
                    <strong>{{ item.name }}</strong>
                    <span class="muted">{{ item.promptAnchorText }}</span>
                  </div>
                  <span class="btn sm primary">+ Clone</span>
                </button>
              }
            </div>
          }
        </div>
      }

      <!-- Quick-add strip (all controls directly reachable) -->
      <div class="lookbook-form">
        <select
          class="input"
          aria-label="Lookbook kind"
          data-testid="lb-kind-select"
          [ngModel]="lbKind()"
          (ngModelChange)="lbKind.set($event)">
          @for (k of lookbookKinds(); track k.value) {
            <option [value]="k.value">{{ k.label }}</option>
          }
        </select>
        <input
          class="input"
          data-testid="lb-name-input"
          [ngModel]="lbName()"
          (ngModelChange)="lbName.set($event)"
          placeholder="Name (e.g. Detective Mara)" />
        <input
          class="input"
          data-testid="lb-anchor-input"
          [ngModel]="lbAnchor()"
          (ngModelChange)="lbAnchor.set($event)"
          placeholder="Prompt anchor (e.g. woman in trenchcoat, silver bob)" />
        <label class="btn sm" [title]="lbRefFile()?.name || 'Upload reference image'">
          {{ lbRefFile() ? lbRefFile()!.name : '+ Ref Image' }}
          <input type="file" hidden accept="image/*" data-testid="lb-ref-input" (change)="onLookbookFile($event)" />
        </label>
        @if (imageAssets().length > 0) {
          <select
            class="input asset-pick"
            aria-label="Pick existing asset"
            data-testid="lb-existing-asset-select"
            [ngModel]="lbSelectedAssetId()"
            (ngModelChange)="lbSelectedAssetId.set($event)">
            <option value="">Or pick asset…</option>
            @for (a of imageAssets(); track a.id) {
              <option [value]="a.id">{{ a.label || a.originalFileName }}</option>
            }
          </select>
        }
        <button
          type="button"
          class="btn primary sm"
          data-testid="lb-add-btn"
          [disabled]="!lbName().trim() || busy()"
          (click)="addLookbook()">
          Add Lookbook
        </button>
      </div>

      @if (lookbooks().length > 0) {
        <div class="lookbook-strip" data-testid="lookbook-grid">
          @for (lb of lookbooks(); track lb.id) {
            <div class="lb-card" [attr.data-testid]="'lb-card-' + lb.id">
              @if (lb.primaryReferenceThumbUrl) {
                <img [src]="lb.primaryReferenceThumbUrl" [alt]="lb.name" />
              } @else {
                <div class="lb-no-thumb">{{ lb.kind.slice(0, 3).toUpperCase() }}</div>
              }
              <div class="lb-body">
                <div class="b-top">
                  <span class="badge accent">{{ lb.kind }}</span>
                  <div class="lb-actions">
                    <button
                      type="button"
                      class="btn sm"
                      title="Select this lookbook in Generate Takes"
                      (click)="useInPrompt.emit(lb.id)">
                      Use
                    </button>
                    <button
                      type="button"
                      class="btn sm"
                      [attr.data-testid]="'lb-edit-' + lb.id"
                      (click)="openEdit(lb)">
                      Edit
                    </button>
                    <button
                      type="button"
                      class="btn sm danger"
                      aria-label="Remove lookbook subject"
                      (click)="removeLookbook(lb)">
                      ×
                    </button>
                  </div>
                </div>
                <strong>{{ lb.name }}</strong>
                <div class="muted clamp-2" [title]="lb.promptAnchorText">{{ lb.promptAnchorText || 'No prompt anchor' }}</div>
                @if (lb.notes) {
                  <div class="lb-notes muted">{{ lb.notes }}</div>
                }
              </div>
            </div>
          }
        </div>
      } @else {
        <p class="muted empty-hint">Add a character, location, prop, or lighting rig to lock visual continuity across shots.</p>
      }
    </section>

    @if (editingSubject(); as subj) {
      <div class="modal-backdrop" (click)="editingSubject.set(null)">
        <div
          class="card edit-dialog"
          role="dialog"
          aria-modal="true"
          aria-label="Edit Lookbook Subject"
          data-testid="lb-edit-modal"
          (click)="$event.stopPropagation()">
          <div class="head-row">
            <h3>Edit Lookbook Subject</h3>
            <button type="button" class="btn sm" aria-label="Close" (click)="editingSubject.set(null)">✕</button>
          </div>
          <div class="two-col">
            <div class="field">
              <label for="lb-edit-kind">Kind</label>
              <select id="lb-edit-kind" class="input" [ngModel]="editKind()" (ngModelChange)="editKind.set($event)">
                @for (k of lookbookKinds(); track k.value) {
                  <option [value]="k.value">{{ k.label }}</option>
                }
              </select>
            </div>
            <div class="field">
              <label for="lb-edit-name">Name</label>
              <input id="lb-edit-name" class="input" [ngModel]="editName()" (ngModelChange)="editName.set($event)" />
            </div>
          </div>
          <div class="field">
            <label for="lb-edit-anchor">Prompt Anchor Text</label>
            <textarea id="lb-edit-anchor" class="input" rows="2" [ngModel]="editAnchor()" (ngModelChange)="editAnchor.set($event)"></textarea>
          </div>
          <div class="field">
            <label for="lb-edit-notes">Notes</label>
            <input id="lb-edit-notes" class="input" [ngModel]="editNotes()" (ngModelChange)="editNotes.set($event)" placeholder="Wardrobe, lens, or continuity notes..." />
          </div>
          <div class="field">
            <label for="lb-edit-asset">Reference Image Asset</label>
            <select id="lb-edit-asset" class="input" [ngModel]="editAssetId()" (ngModelChange)="editAssetId.set($event)">
              <option value="">(None)</option>
              @for (a of imageAssets(); track a.id) {
                <option [value]="a.id">{{ a.label || a.originalFileName }}</option>
              }
            </select>
          </div>
          <div class="dialog-actions">
            <button type="button" class="btn primary" [disabled]="!editName().trim() || busy()" (click)="saveEdit(subj.id)">Save Changes</button>
            <button type="button" class="btn" (click)="editingSubject.set(null)">Cancel</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: [`
    .head-row { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; margin-bottom: 10px; }
    .title-row { display: flex; align-items: center; gap: 8px; h3 { margin: 0; font-size: 15px; } }
    .head-actions { display: flex; gap: 6px; }
    .lookbook-form {
      display: grid;
      grid-template-columns: 125px minmax(140px, 1fr) minmax(180px, 1.5fr) auto auto auto;
      gap: 8px; align-items: center;
    }
    @media (max-width: 1050px) { .lookbook-form { grid-template-columns: 1fr 1fr; } }
    @media (max-width: 640px) { .lookbook-form { grid-template-columns: 1fr; } }
    .asset-pick { max-width: 170px; }
    .lookbook-strip {
      display: flex; gap: 10px; overflow-x: auto; padding: 10px 2px 4px; margin-top: 8px;
    }
    .lb-card {
      flex: 0 0 280px; border: 1px solid var(--border); border-radius: 8px; padding: 10px; background: var(--bg);
      display: flex; gap: 10px; align-items: flex-start;
      img, .lb-no-thumb { width: 56px; height: 56px; object-fit: cover; border-radius: 6px; flex-shrink: 0; }
      .lb-no-thumb { background: var(--surface-2); display: grid; place-items: center; font-size: 11px; font-weight: 700; color: var(--muted); }
    }
    .lb-body { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 4px; font-size: 12px; }
    .b-top { display: flex; justify-content: space-between; align-items: center; gap: 4px; }
    .lb-actions { display: flex; gap: 4px; }
    .clamp-2 { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .lb-notes { font-style: italic; font-size: 11px; }
    .empty-hint { margin: 10px 0 0; }
    .reuse-box { border: 1px solid var(--border); border-radius: 8px; padding: 10px; background: var(--bg); margin-bottom: 10px; display: flex; flex-direction: column; gap: 8px; }
    .reuse-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
    .reuse-list { display: grid; grid-template-columns: repeat(auto-fill, minmax(250px, 1fr)); gap: 8px; max-height: 220px; overflow-y: auto; }
    .reuse-item {
      display: flex; align-items: center; gap: 8px; padding: 8px; border-radius: 8px; border: 1px solid var(--border);
      background: var(--surface); color: var(--text); text-align: left; cursor: pointer;
      img { width: 40px; height: 40px; border-radius: 6px; object-fit: cover; flex-shrink: 0; }
      &:hover { border-color: var(--accent); }
    }
    .reuse-meta { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; font-size: 12px; }
    .modal-backdrop { position: fixed; inset: 0; background: rgba(0, 0, 0, 0.72); z-index: 105; display: grid; place-items: center; padding: 18px; }
    .edit-dialog { width: min(500px, 100%); display: flex; flex-direction: column; gap: 10px; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .dialog-actions { display: flex; gap: 8px; margin-top: 4px; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class SceneLookbookStripComponent {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly taxonomies = inject(TaxonomyStoreService);

  readonly sceneBoardId = input.required<string>();
  readonly lookbooks = input<LookbookSubject[]>([]);
  readonly sceneAssets = input<Asset[]>([]);

  readonly changed = output<void>();
  readonly useInPrompt = output<string>();
  readonly statusMessage = output<string>();

  readonly lookbookKinds = this.taxonomies.activeLookbookKinds;
  readonly lbKind = signal<LookbookKind>('Character');
  readonly lbName = signal('');
  readonly lbAnchor = signal('');
  readonly lbRefFile = signal<File | null>(null);
  readonly lbSelectedAssetId = signal('');
  readonly busy = signal(false);

  readonly reuseOpen = signal(false);
  readonly allLookbooks = signal<LookbookSubject[]>([]);
  readonly libraryAssets = signal<Asset[]>([]);

  readonly editingSubject = signal<LookbookSubject | null>(null);
  readonly editKind = signal<LookbookKind>('Character');
  readonly editName = signal('');
  readonly editAnchor = signal('');
  readonly editNotes = signal('');
  readonly editAssetId = signal('');

  readonly imageAssets = computed(() => {
    const merged = new Map<string, Asset>();
    for (const a of this.sceneAssets()) {
      if (a.mediaType === 'Image') merged.set(a.id, a);
    }
    for (const a of this.libraryAssets()) {
      if (a.mediaType === 'Image' && !merged.has(a.id)) merged.set(a.id, a);
    }
    return Array.from(merged.values());
  });

  readonly reusableLookbooks = computed(() => {
    const curBoard = this.sceneBoardId();
    const existingNames = new Set(this.lookbooks().map(l => l.name.toLowerCase()));
    return this.allLookbooks().filter(
      l => l.sceneBoardId !== curBoard && !existingNames.has(l.name.toLowerCase())
    );
  });

  onLookbookFile(ev: Event): void {
    const inputEl = ev.target as HTMLInputElement;
    this.lbRefFile.set(inputEl.files?.[0] ?? null);
  }

  toggleReusePopover(): void {
    const next = !this.reuseOpen();
    this.reuseOpen.set(next);
    if (next) {
      this.api.getLookbooks().subscribe(list => this.allLookbooks.set(list));
    }
  }

  cloneLookbook(source: LookbookSubject): void {
    this.busy.set(true);
    this.api.createLookbookSubject(this.sceneBoardId(), {
      kind: source.kind,
      name: source.name,
      promptAnchorText: source.promptAnchorText,
      notes: source.notes ?? undefined,
      primaryReferenceAssetId: source.primaryReferenceAssetId ?? undefined,
    }).subscribe({
      next: created => {
        this.busy.set(false);
        this.reuseOpen.set(false);
        this.statusMessage.emit(`Cloned lookbook ${created.kind}: ${created.name}`);
        this.changed.emit();
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to clone lookbook'));
      },
    });
  }

  addLookbook(): void {
    const name = this.lbName().trim();
    if (!name) return;
    this.busy.set(true);

    const file = this.lbRefFile();
    const submitSubject = (refAssetId?: string) => {
      this.api.createLookbookSubject(this.sceneBoardId(), {
        kind: this.lbKind(),
        name,
        promptAnchorText: this.lbAnchor().trim(),
        primaryReferenceAssetId: refAssetId || this.lbSelectedAssetId() || undefined,
      }).subscribe({
        next: created => {
          this.busy.set(false);
          this.lbName.set('');
          this.lbAnchor.set('');
          this.lbRefFile.set(null);
          this.lbSelectedAssetId.set('');
          this.statusMessage.emit(`Added lookbook ${created.kind}: ${created.name}`);
          this.changed.emit();
        },
        error: e => {
          this.busy.set(false);
          this.fb.error(this.fb.extractError(e, 'Failed to add lookbook'));
        },
      });
    };

    if (file) {
      this.api.uploadAsset(file, { sceneBoardId: this.sceneBoardId() }).subscribe({
        next: asset => submitSubject(asset.id),
        error: e => {
          this.busy.set(false);
          this.fb.error(this.fb.extractError(e, 'Reference upload failed'));
        },
      });
    } else {
      submitSubject();
    }
  }

  openEdit(lb: LookbookSubject): void {
    this.editingSubject.set(lb);
    this.editKind.set(lb.kind);
    this.editName.set(lb.name);
    this.editAnchor.set(lb.promptAnchorText);
    this.editNotes.set(lb.notes ?? '');
    this.editAssetId.set(lb.primaryReferenceAssetId ?? '');
    if (this.libraryAssets().length === 0) {
      this.api.getAssets('Image').subscribe(res => this.libraryAssets.set(res.items));
    }
  }

  saveEdit(subjectId: string): void {
    const name = this.editName().trim();
    if (!name) return;
    this.busy.set(true);
    this.api.updateLookbookSubject(subjectId, {
      kind: this.editKind(),
      name,
      promptAnchorText: this.editAnchor().trim(),
      notes: this.editNotes().trim() || undefined,
      primaryReferenceAssetId: this.editAssetId() || undefined,
    }).subscribe({
      next: updated => {
        this.busy.set(false);
        this.editingSubject.set(null);
        this.fb.ok(`Updated "${updated.name}"`);
        this.changed.emit();
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to update lookbook'));
      },
    });
  }

  async removeLookbook(lb: LookbookSubject): Promise<void> {
    const ok = await this.fb.confirm({
      title: 'Remove Lookbook Subject?',
      message: `Remove "${lb.name}" from this scene? Existing clips will remain intact.`,
      confirmLabel: 'Remove',
      danger: true,
    });
    if (!ok) return;

    this.api.deleteLookbookSubject(lb.id).subscribe({
      next: () => {
        this.fb.ok(`Removed lookbook "${lb.name}"`);
        this.changed.emit();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to remove lookbook subject')),
    });
  }
}
