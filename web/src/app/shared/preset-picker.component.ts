import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { PresetCategory, PromptPreset } from '../core/models';
import { StudioApiService } from '../core/studio-api.service';
import { StudioFeedbackService } from '../core/studio-feedback.service';
import { TaxonomyStoreService } from '../core/taxonomy-store.service';

@Component({
  selector: 'app-preset-picker',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <details class="preset-bar" data-testid="preset-bar" [open]="expandedByDefault()">
      <summary>
        <span>Cinematography Preset Packs</span>
        <span class="summary-right">
          @if (selectedKeys().length > 0) {
            <span class="badge accent">{{ selectedKeys().length }} selected</span>
          }
          <span class="muted summary-count">{{ presets().length }} presets</span>
        </span>
      </summary>

      <div class="preset-body">
        @for (grp of presetGroups(); track grp.category) {
          @if (grp.items.length > 0) {
            <div class="preset-group">
              <div class="preset-cat">{{ grp.label }}</div>
              <div class="preset-chips">
                @for (p of grp.items; track p.id) {
                  <button
                    type="button"
                    class="btn sm"
                    [class.primary]="isSelected(p.key)"
                    [attr.data-testid]="'preset-chip-' + p.key"
                    [title]="chipTooltip(p)"
                    (click)="togglePreset(p.key)">
                    {{ p.label }}
                  </button>
                }
              </div>
            </div>
          }
        }

        <div class="preset-actions">
          @if (mode() === 'compose') {
            <button
              type="button"
              class="btn sm primary"
              data-testid="apply-preset-sweep-btn"
              [disabled]="selectedKeys().length === 0"
              (click)="applyRequested.emit()">
              {{ composeMode() === 'batch' ? 'Expand Prompt × Presets' : 'Append Presets to Prompt' }}
            </button>
            @if (canUndo()) {
              <button
                type="button"
                class="btn sm"
                data-testid="undo-preset-expand-btn"
                (click)="undoRequested.emit()">
                Undo Expansion
              </button>
            }
          }
          <button
            type="button"
            class="btn sm"
            (click)="selectedKeys.set([])"
            [disabled]="selectedKeys().length === 0">
            Clear Selection
          </button>
          <button
            type="button"
            class="btn sm"
            data-testid="preset-custom-toggle"
            (click)="showCustomPreset.set(!showCustomPreset())">
            {{ showCustomPreset() ? 'Close Custom' : '+ Custom Preset' }}
          </button>
          <button
            type="button"
            class="btn sm"
            data-testid="preset-manage-btn"
            (click)="openManageModal()">
            Manage Presets
          </button>
        </div>

        @if (showCustomPreset()) {
          <div class="custom-preset-form" data-testid="custom-preset-form">
            <select
              class="input"
              aria-label="Custom preset category"
              [ngModel]="customCategory()"
              (ngModelChange)="customCategory.set($event)">
              @for (cat of presetCategories(); track cat.value) {
                <option [value]="cat.value">{{ cat.label }}</option>
              }
            </select>
            <input
              class="input"
              data-testid="preset-custom-label"
              [ngModel]="customLabel()"
              (ngModelChange)="customLabel.set($event)"
              placeholder="Label (e.g. Moody Rain Neon)" />
            <input
              class="input"
              data-testid="preset-custom-fragment"
              [ngModel]="customFragment()"
              (ngModelChange)="customFragment.set($event)"
              placeholder="Prompt fragment..." />
            <button
              type="button"
              class="btn sm primary"
              data-testid="preset-custom-save"
              (click)="saveCustomPreset()">
              Save Preset
            </button>
          </div>
        }
      </div>
    </details>

    @if (manageOpen()) {
      <div class="modal-backdrop" (click)="manageOpen.set(false)">
        <div
          class="card manage-dialog"
          role="dialog"
          aria-modal="true"
          aria-label="Manage Cinematography Presets"
          data-testid="preset-manage-modal"
          (click)="$event.stopPropagation()">
          <div class="head-row">
            <h3>Manage Custom Presets</h3>
            <div class="head-actions">
              <button type="button" class="btn sm" data-testid="preset-export-btn" (click)="exportPresetsJson()">
                Export JSON
              </button>
              <label class="btn sm">
                Import JSON
                <input type="file" hidden accept=".json,application/json" data-testid="preset-import-input" (change)="importPresetsJson($event)" />
              </label>
              <button type="button" class="btn sm" aria-label="Close" (click)="manageOpen.set(false)">✕</button>
            </div>
          </div>

          @if (customPresets().length === 0) {
            <p class="muted">No custom presets yet. Create one with "+ Custom Preset" or import a preset pack JSON.</p>
          } @else {
            <div class="manage-list">
              @for (p of customPresets(); track p.id) {
                <div class="manage-row" [attr.data-testid]="'manage-preset-' + p.key">
                  @if (editingId() === p.id) {
                    <select class="input sm-cat" aria-label="Category" [ngModel]="editCategory()" (ngModelChange)="editCategory.set($event)">
                      @for (cat of presetCategories(); track cat.value) {
                        <option [value]="cat.value">{{ cat.label }}</option>
                      }
                    </select>
                    <input class="input" [ngModel]="editLabel()" (ngModelChange)="editLabel.set($event)" placeholder="Label" />
                    <input class="input" [ngModel]="editFragment()" (ngModelChange)="editFragment.set($event)" placeholder="Prompt fragment" />
                    <button type="button" class="btn sm primary" (click)="saveEdit(p)">Save</button>
                    <button type="button" class="btn sm" (click)="editingId.set(null)">Cancel</button>
                  } @else {
                    <span class="badge">{{ p.category }}</span>
                    <strong>{{ p.label }}</strong>
                    <span class="muted frag">{{ p.promptFragment }}</span>
                    <button type="button" class="btn sm" (click)="startEdit(p)">Edit</button>
                    <button type="button" class="btn sm danger" (click)="removePreset(p)">Delete</button>
                  }
                </div>
              }
            </div>
          }
        </div>
      </div>
    }
  `,
  styles: [`
    .preset-bar {
      border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px;
      background: rgba(255, 255, 255, 0.02);
      summary {
        cursor: pointer; font-size: 12px; font-weight: 600;
        display: flex; align-items: center; justify-content: space-between; gap: 8px;
      }
    }
    .summary-right { display: inline-flex; align-items: center; gap: 6px; }
    .summary-count { font-weight: 400; font-size: 11px; }
    .preset-body { display: flex; flex-direction: column; gap: 8px; margin-top: 10px; }
    .preset-group { display: flex; flex-direction: column; gap: 4px; }
    .preset-cat { font-size: 11px; color: var(--muted); font-weight: 600; }
    .preset-chips { display: flex; flex-wrap: wrap; gap: 5px; }
    .preset-actions { display: flex; flex-wrap: wrap; gap: 6px; padding-top: 4px; }
    .custom-preset-form { display: grid; grid-template-columns: 140px 1fr 1.5fr auto; gap: 6px; align-items: center; }
    @media (max-width: 780px) { .custom-preset-form { grid-template-columns: 1fr; } }
    .modal-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.72); z-index: 105;
      display: grid; place-items: center; padding: 18px;
    }
    .manage-dialog { width: min(780px, 100%); max-height: 82vh; overflow-y: auto; display: flex; flex-direction: column; gap: 12px; }
    .head-row { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; h3 { margin: 0; font-size: 16px; } }
    .head-actions { display: flex; gap: 6px; flex-wrap: wrap; }
    .manage-list { display: flex; flex-direction: column; gap: 6px; }
    .manage-row {
      display: grid; grid-template-columns: auto minmax(120px, 180px) 1fr auto auto; gap: 8px; align-items: center;
      padding: 8px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg);
    }
    .sm-cat { min-width: 120px; }
    .frag { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 12px; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class PresetPickerComponent {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly taxonomies = inject(TaxonomyStoreService);

  readonly presets = input<PromptPreset[]>([]);
  readonly mode = input<'compose' | 'selection'>('selection');
  readonly composeMode = input<'batch' | 'single'>('batch');
  readonly canUndo = input<boolean>(false);
  readonly expandedByDefault = input<boolean>(false);

  readonly selectedKeys = model<string[]>([]);
  readonly applyRequested = output<void>();
  readonly undoRequested = output<void>();
  readonly presetsChanged = output<PromptPreset[]>();

  readonly presetCategories = this.taxonomies.activePresetCategories;
  readonly showCustomPreset = signal(false);
  readonly customCategory = signal<PresetCategory>('LightingStock');
  readonly customLabel = signal('');
  readonly customFragment = signal('');

  readonly manageOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  readonly editCategory = signal<PresetCategory>('LightingStock');
  readonly editLabel = signal('');
  readonly editFragment = signal('');

  readonly presetGroups = computed(() => {
    const all = this.presets();
    return this.taxonomies.presetCategories().map(d => ({
      category: d.value as PresetCategory,
      label: d.label,
      items: all.filter(p => p.category === d.value),
    }));
  });

  readonly customPresets = computed(() => this.presets().filter(p => !p.isBuiltIn));

  isSelected(key: string): boolean {
    return this.selectedKeys().includes(key);
  }

  togglePreset(key: string): void {
    this.selectedKeys.update(cur =>
      cur.includes(key) ? cur.filter(k => k !== key) : [...cur, key]
    );
  }

  chipTooltip(p: PromptPreset): string {
    if (!p.cameraMetaJson) return p.promptFragment;
    try {
      const meta = JSON.parse(p.cameraMetaJson) as Record<string, unknown>;
      const metaSummary = Object.entries(meta)
        .map(([k, v]) => `${k}: ${v}`)
        .join(' · ');
      return `${p.promptFragment}\n[${metaSummary}]`;
    } catch {
      return p.promptFragment;
    }
  }

  saveCustomPreset(): void {
    const label = this.customLabel().trim();
    const promptFragment = this.customFragment().trim();
    if (!label || !promptFragment) return;

    this.api.createPreset({
      category: this.customCategory(),
      label,
      promptFragment,
    }).subscribe({
      next: created => {
        const nextList = [...this.presets(), created];
        this.presetsChanged.emit(nextList);
        this.selectedKeys.update(cur => [...cur, created.key]);
        this.customLabel.set('');
        this.customFragment.set('');
        this.showCustomPreset.set(false);
        this.fb.ok(`Saved preset "${created.label}"`);
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to save preset')),
    });
  }

  openManageModal(): void {
    this.editingId.set(null);
    this.manageOpen.set(true);
  }

  startEdit(p: PromptPreset): void {
    this.editingId.set(p.id);
    this.editCategory.set(p.category);
    this.editLabel.set(p.label);
    this.editFragment.set(p.promptFragment);
  }

  saveEdit(p: PromptPreset): void {
    const label = this.editLabel().trim();
    const promptFragment = this.editFragment().trim();
    if (!label || !promptFragment) return;

    this.api.updatePreset(p.id, {
      category: this.editCategory(),
      packKey: p.packKey,
      key: p.key,
      label,
      promptFragment,
      cameraMetaJson: p.cameraMetaJson ?? undefined,
    }).subscribe({
      next: updated => {
        this.presetsChanged.emit(this.presets().map(x => (x.id === updated.id ? updated : x)));
        this.editingId.set(null);
        this.fb.ok(`Updated "${updated.label}"`);
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to update preset')),
    });
  }

  async removePreset(p: PromptPreset): Promise<void> {
    const ok = await this.fb.confirm({
      title: 'Delete Custom Preset?',
      message: `Delete "${p.label}"?`,
      confirmLabel: 'Delete',
      danger: true,
    });
    if (!ok) return;

    this.api.deletePreset(p.id).subscribe({
      next: () => {
        this.presetsChanged.emit(this.presets().filter(x => x.id !== p.id));
        this.selectedKeys.update(cur => cur.filter(k => k !== p.key));
        this.fb.ok(`Deleted "${p.label}"`);
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to delete preset')),
    });
  }

  exportPresetsJson(): void {
    this.api.exportPresets().subscribe({
      next: data => {
        const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = 'film-presets.json';
        a.click();
        URL.revokeObjectURL(url);
        this.fb.ok(`Exported ${data.presets.length} presets`);
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to export presets')),
    });
  }

  importPresetsJson(ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;

    const reader = new FileReader();
    reader.onload = () => {
      try {
        const parsed = JSON.parse(String(reader.result)) as {
          presets?: { category?: string; label: string; promptFragment: string; packKey?: string; key?: string; cameraMetaJson?: string }[];
        };
        const items = Array.isArray(parsed) ? parsed : parsed.presets;
        if (!Array.isArray(items) || items.length === 0) {
          this.fb.error('No presets found in JSON file.');
          return;
        }
        this.api.importPresets(items).subscribe({
          next: res => {
            this.api.getPresets().subscribe(list => this.presetsChanged.emit(list));
            this.fb.ok(`Imported presets (${res.createdCount} created, ${res.updatedCount} updated)`);
          },
          error: err => this.fb.error(this.fb.extractError(err, 'Failed to import presets')),
        });
      } catch {
        this.fb.error('Invalid JSON preset file.');
      }
    };
    reader.readAsText(file);
  }
}
