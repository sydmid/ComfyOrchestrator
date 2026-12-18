import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { TaxonomyGroupKey, TaxonomyItemDto, UpsertTaxonomyItemRequest } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { TaxonomyStoreService } from '../../core/taxonomy-store.service';

interface GroupTab {
  key: TaxonomyGroupKey;
  label: string;
  domain: string;
  subtitle: string;
}

const GROUP_TABS: GroupTab[] = [
  { key: 'shot-archetype', label: 'Shot Archetypes', domain: 'reel-factory', subtitle: 'Reel Factory video shot types & prompt templates' },
  { key: 'material-category', label: 'Material Categories', domain: 'reel-factory', subtitle: 'Interior material verticals & texture prompt cues' },
  { key: 'preset-category', label: 'Preset Categories', domain: 'film-studio', subtitle: 'Film Studio cinematography preset axes' },
  { key: 'lookbook-kind', label: 'Lookbook Kinds', domain: 'film-studio', subtitle: 'SceneBoard continuity subject kinds' },
];

@Component({
  selector: 'app-taxonomies-page',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page-head">
      <div>
        <h1>Taxonomies</h1>
        <p class="sub">Manage dynamic creative classifications, prompt templates, and bilingual labels across Reel Factory &amp; Film Studio.</p>
      </div>
      <div class="head-actions">
        <button type="button" class="btn sm" data-testid="tax-sync-defaults" (click)="syncDefaults()">Sync Defaults</button>
        <button type="button" class="btn sm" data-testid="tax-export" (click)="exportPack()">Export JSON</button>
        <label class="btn sm file-btn">
          Import JSON
          <input type="file" accept=".json,application/json" hidden (change)="onImportFile($event)" />
        </label>
        <button type="button" class="btn primary" data-testid="tax-add-btn" (click)="openCreate()">+ Add Item</button>
      </div>
    </div>

    <div class="tabs" role="tablist">
      @for (tab of tabs; track tab.key) {
        <button
          type="button"
          role="tab"
          class="tab-btn"
          [attr.data-testid]="'tax-tab-' + tab.key"
          [class.active]="activeGroup() === tab.key"
          [attr.aria-selected]="activeGroup() === tab.key"
          (click)="selectGroup(tab.key)">
          {{ tab.label }}
          <span class="pill">{{ countFor(tab.key) }}</span>
        </button>
      }
    </div>

    <div class="toolbar">
      <input
        type="search"
        class="input search-input"
        data-testid="tax-search"
        placeholder="Search by code, EN/FA name..."
        [ngModel]="search()"
        (ngModelChange)="search.set($event)" />
      <label class="chk">
        <input type="checkbox" [ngModel]="showInactive()" (ngModelChange)="showInactive.set($event)" />
        Show inactive
      </label>
      <span class="group-sub">{{ activeTabMeta().subtitle }}</span>
    </div>

    <div class="table-wrap card">
      <table class="tax-table">
        <thead>
          <tr>
            <th>Order</th>
            <th>Code</th>
            <th>Label (EN / FA)</th>
            <th>Short</th>
            <th>Origin</th>
            <th>Status</th>
            <th class="right">Actions</th>
          </tr>
        </thead>
        <tbody>
          @for (item of filteredItems(); track item.id) {
            <tr [class.inactive-row]="!item.isActive" [attr.data-testid]="'tax-row-' + item.code">
              <td class="mono">{{ item.sortOrder }}</td>
              <td class="mono">
                <span class="code-pill" [style.border-color]="item.badgeColor || 'var(--border)'">{{ item.code }}</span>
              </td>
              <td>
                <div class="en-name">{{ item.displayNameEn }}</div>
                @if (item.displayNameFa) {
                  <div class="fa-name" dir="auto">{{ item.displayNameFa }}</div>
                }
              </td>
              <td>{{ item.shortLabel || '—' }}</td>
              <td>
                @if (item.isSystem) {
                  <span class="badge">System</span>
                } @else {
                  <span class="badge accent">Custom</span>
                }
              </td>
              <td>
                <span class="badge" [class.ok]="item.isActive" [class.warn]="!item.isActive">
                  {{ item.isActive ? 'Active' : 'Inactive' }}
                </span>
              </td>
              <td class="right actions-cell">
                <button type="button" class="btn sm" [attr.data-testid]="'tax-edit-' + item.code" (click)="openEdit(item)">Edit</button>
                <button
                  type="button"
                  class="btn sm"
                  [attr.data-testid]="'tax-toggle-' + item.code"
                  (click)="toggleActive(item)">
                  {{ item.isActive ? 'Deactivate' : 'Activate' }}
                </button>
                @if (!item.isSystem) {
                  <button
                    type="button"
                    class="btn sm danger"
                    [attr.data-testid]="'tax-delete-' + item.code"
                    (click)="deleteItem(item)">
                    Delete
                  </button>
                }
              </td>
            </tr>
          } @empty {
            <tr>
              <td colspan="7" class="empty">No taxonomy items match the current filter.</td>
            </tr>
          }
        </tbody>
      </table>
    </div>

    @if (drawerOpen()) {
      <div class="drawer-backdrop" (click)="closeDrawer()">
        <div class="drawer card" (click)="$event.stopPropagation()">
          <div class="drawer-head">
            <h2>{{ editingId() ? 'Edit' : 'Add' }} {{ activeTabMeta().label }}</h2>
            <button type="button" class="btn sm" (click)="closeDrawer()">×</button>
          </div>

          <form class="drawer-form" (ngSubmit)="save()">
            <div class="grid2">
              <label>
                <span>Code (slug)</span>
                <input
                  type="text"
                  class="input"
                  name="code"
                  data-testid="tax-form-code"
                  [disabled]="!!editingId()"
                  placeholder="Auto from EN name if blank"
                  [(ngModel)]="formCode" />
              </label>
              <label>
                <span>Sort Order</span>
                <input type="number" class="input" name="sortOrder" data-testid="tax-form-sort" [(ngModel)]="formSortOrder" />
              </label>
            </div>

            <label>
              <span>Display Name (EN) *</span>
              <input type="text" class="input" name="displayNameEn" data-testid="tax-form-name-en" required [(ngModel)]="formNameEn" />
            </label>

            <div class="grid2">
              <label>
                <span>Display Name (FA)</span>
                <input type="text" class="input" name="displayNameFa" dir="auto" data-testid="tax-form-name-fa" [(ngModel)]="formNameFa" />
              </label>
              <label>
                <span>Short Label</span>
                <input type="text" class="input" name="shortLabel" data-testid="tax-form-short" [(ngModel)]="formShortLabel" />
              </label>
            </div>

            <label>
              <span>Badge Color (Hex)</span>
              <input type="text" class="input" name="badgeColor" placeholder="#38bdf8" [(ngModel)]="formBadgeColor" />
            </label>

            @if (activeGroup() === 'shot-archetype') {
              <label>
                <span>Prompt Template (supports &#123;name&#125; &amp; &#123;cue&#125;)</span>
                <textarea class="input" rows="3" name="promptTemplate" data-testid="tax-form-prompt-tpl" [(ngModel)]="metaPromptTemplate"></textarea>
              </label>
              <label>
                <span>Visual Cue Template (supports &#123;name&#125;)</span>
                <input type="text" class="input" name="visualCueTemplate" data-testid="tax-form-cue-tpl" [(ngModel)]="metaVisualCueTemplate" />
              </label>
              <div class="grid2">
                <label>
                  <span>Semantic Claim Slot</span>
                  <select class="input" name="semanticClaimSlot" data-testid="tax-form-claim-slot" [(ngModel)]="metaSemanticClaimSlot">
                    <option value="">None</option>
                    <option value="Hook">Hook</option>
                    <option value="Durability">Durability</option>
                    <option value="UseCase">UseCase</option>
                    <option value="Luxury">Luxury</option>
                    <option value="Comparison">Comparison</option>
                    <option value="Cta">Cta</option>
                  </select>
                </label>
                <label>
                  <span>RTL Caption Template (FA)</span>
                  <input type="text" class="input" dir="auto" name="rtlCaptionTemplateFa" [(ngModel)]="metaRtlCaptionFa" />
                </label>
              </div>
              <label class="chk">
                <input type="checkbox" name="preferSellingPoint" [(ngModel)]="metaPreferSellingPoint" />
                Prefer selling point for RTL caption stub when available
              </label>
            } @else if (activeGroup() === 'material-category') {
              <label>
                <span>Category Prompt Cue (injected as &#123;cue&#125;)</span>
                <textarea class="input" rows="3" name="categoryPromptCue" data-testid="tax-form-cat-cue" [(ngModel)]="metaCategoryCue"></textarea>
              </label>
            } @else {
              <label>
                <span>Description</span>
                <textarea class="input" rows="2" name="description" [(ngModel)]="metaDescription"></textarea>
              </label>
            }

            <div class="drawer-actions">
              <button type="button" class="btn" (click)="closeDrawer()">Cancel</button>
              <button type="submit" class="btn primary" data-testid="tax-form-save" [disabled]="saving()">
                {{ saving() ? 'Saving...' : 'Save' }}
              </button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
  styles: [`
    .page-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; margin-bottom: 14px; flex-wrap: wrap; }
    .page-head h1 { margin: 0 0 4px; font-size: 20px; }
    .sub { margin: 0; color: var(--muted); font-size: 13px; }
    .head-actions { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
    .file-btn { cursor: pointer; display: inline-flex; align-items: center; }
    .tabs { display: flex; gap: 6px; flex-wrap: wrap; margin-bottom: 12px; }
    .tab-btn {
      background: var(--surface); border: 1px solid var(--border); color: var(--muted);
      padding: 6px 12px; border-radius: 8px; cursor: pointer; font-size: 13px; font-weight: 500;
      display: inline-flex; align-items: center; gap: 6px;
      &.active { color: var(--text); border-color: var(--accent); background: rgba(124, 92, 255, 0.12); }
    }
    .pill { font-size: 11px; padding: 1px 6px; border-radius: 999px; background: var(--surface-2); color: var(--muted); }
    .toolbar { display: flex; gap: 12px; align-items: center; margin-bottom: 12px; flex-wrap: wrap; }
    .search-input { max-width: 280px; }
    .chk { display: inline-flex; align-items: center; gap: 6px; font-size: 13px; color: var(--muted); cursor: pointer; }
    .group-sub { color: var(--muted); font-size: 12px; margin-left: auto; }
    .table-wrap { overflow-x: auto; padding: 0; }
    .tax-table { width: 100%; border-collapse: collapse; font-size: 13px; }
    .tax-table th, .tax-table td { padding: 9px 12px; border-bottom: 1px solid var(--border); text-align: left; }
    .tax-table th { font-size: 11.5px; text-transform: uppercase; letter-spacing: 0.04em; color: var(--muted); }
    .tax-table .right { text-align: right; }
    .actions-cell { display: flex; gap: 6px; justify-content: flex-end; }
    .inactive-row { opacity: 0.55; }
    .mono { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; font-size: 12px; }
    .code-pill { padding: 2px 7px; border-radius: 6px; border: 1px solid var(--border); background: var(--surface-2); }
    .en-name { font-weight: 500; }
    .fa-name { color: var(--muted); font-size: 12px; margin-top: 2px; }
    .empty { text-align: center; color: var(--muted); padding: 28px !important; }
    .drawer-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.55); z-index: 80;
      display: flex; justify-content: flex-end;
    }
    .drawer {
      width: min(460px, 96vw); height: 100%; overflow-y: auto; border-radius: 0;
      padding: 18px; display: flex; flex-direction: column; gap: 14px;
    }
    .drawer-head { display: flex; justify-content: space-between; align-items: center; }
    .drawer-head h2 { margin: 0; font-size: 17px; }
    .drawer-form { display: flex; flex-direction: column; gap: 12px; }
    .drawer-form label { display: flex; flex-direction: column; gap: 5px; font-size: 12.5px; color: var(--muted); }
    .drawer-form label.chk { flex-direction: row; align-items: center; color: var(--text); }
    .grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .drawer-actions { display: flex; justify-content: flex-end; gap: 8px; margin-top: 6px; }
  `],
})
export class TaxonomiesPage implements OnInit {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly store = inject(TaxonomyStoreService);

  readonly tabs = GROUP_TABS;
  readonly activeGroup = signal<TaxonomyGroupKey>('shot-archetype');
  readonly search = signal('');
  readonly showInactive = signal(true);
  readonly drawerOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  readonly saving = signal(false);

  formCode = '';
  formNameEn = '';
  formNameFa = '';
  formShortLabel = '';
  formBadgeColor = '';
  formSortOrder: number | null = null;
  metaPromptTemplate = '';
  metaVisualCueTemplate = '';
  metaSemanticClaimSlot = '';
  metaRtlCaptionFa = '';
  metaPreferSellingPoint = false;
  metaCategoryCue = '';
  metaDescription = '';

  readonly activeTabMeta = computed(() =>
    this.tabs.find(t => t.key === this.activeGroup()) ?? this.tabs[0]
  );

  readonly filteredItems = computed(() => {
    const q = this.search().trim().toLowerCase();
    const incInactive = this.showInactive();
    return this.store.byGroup(this.activeGroup()).filter(item => {
      if (!incInactive && !item.isActive) return false;
      if (!q) return true;
      return (
        item.code.toLowerCase().includes(q) ||
        item.displayNameEn.toLowerCase().includes(q) ||
        (item.displayNameFa?.toLowerCase().includes(q) ?? false) ||
        (item.shortLabel?.toLowerCase().includes(q) ?? false)
      );
    });
  });

  ngOnInit(): void {
    void this.store.loadAll(true);
  }

  countFor(groupKey: TaxonomyGroupKey): number {
    return this.store.byGroup(groupKey).filter(x => x.isActive).length;
  }

  selectGroup(key: TaxonomyGroupKey): void {
    this.activeGroup.set(key);
  }

  openCreate(): void {
    this.editingId.set(null);
    this.formCode = '';
    this.formNameEn = '';
    this.formNameFa = '';
    this.formShortLabel = '';
    this.formBadgeColor = '';
    this.formSortOrder = null;
    this.metaPromptTemplate = '';
    this.metaVisualCueTemplate = '';
    this.metaSemanticClaimSlot = '';
    this.metaRtlCaptionFa = '';
    this.metaPreferSellingPoint = false;
    this.metaCategoryCue = '';
    this.metaDescription = '';
    this.drawerOpen.set(true);
  }

  openEdit(item: TaxonomyItemDto): void {
    this.editingId.set(item.id);
    this.formCode = item.code;
    this.formNameEn = item.displayNameEn;
    this.formNameFa = item.displayNameFa ?? '';
    this.formShortLabel = item.shortLabel ?? '';
    this.formBadgeColor = item.badgeColor ?? '';
    this.formSortOrder = item.sortOrder;

    const m = item.metadata ?? {};
    this.metaPromptTemplate = String(m['promptTemplate'] ?? '');
    this.metaVisualCueTemplate = String(m['visualCueTemplate'] ?? '');
    this.metaSemanticClaimSlot = String(m['semanticClaimSlot'] ?? '');
    this.metaRtlCaptionFa = String(m['rtlCaptionTemplateFa'] ?? '');
    this.metaPreferSellingPoint = Boolean(m['preferSellingPointForRtlStub'] ?? false);
    this.metaCategoryCue = String(m['categoryPromptCue'] ?? '');
    this.metaDescription = String(m['description'] ?? '');
    this.drawerOpen.set(true);
  }

  closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  async save(): Promise<void> {
    if (!this.formNameEn.trim()) return;
    this.saving.set(true);

    const group = this.activeGroup();
    let metadata: Record<string, unknown> = {};
    if (group === 'shot-archetype') {
      metadata = {
        promptTemplate: this.metaPromptTemplate,
        visualCueTemplate: this.metaVisualCueTemplate,
        semanticClaimSlot: this.metaSemanticClaimSlot || null,
        rtlCaptionTemplateFa: this.metaRtlCaptionFa || null,
        preferSellingPointForRtlStub: this.metaPreferSellingPoint,
      };
    } else if (group === 'material-category') {
      metadata = { categoryPromptCue: this.metaCategoryCue };
    } else {
      metadata = { description: this.metaDescription || null };
    }

    const req: UpsertTaxonomyItemRequest = {
      domain: this.activeTabMeta().domain,
      code: this.formCode.trim() || undefined,
      displayNameEn: this.formNameEn.trim(),
      displayNameFa: this.formNameFa.trim() || null,
      shortLabel: this.formShortLabel.trim() || null,
      badgeColor: this.formBadgeColor.trim() || null,
      sortOrder: this.formSortOrder,
      metadata,
    };

    try {
      const id = this.editingId();
      if (id) {
        await firstValueFrom(this.api.updateTaxonomyItem(group, id, req));
        this.fb.ok('Taxonomy item updated');
      } else {
        await firstValueFrom(this.api.createTaxonomyItem(group, req));
        this.fb.ok('Taxonomy item created');
      }
      await this.store.loadAll(true);
      this.drawerOpen.set(false);
    } catch (e) {
      this.fb.error(this.fb.extractError(e, 'Failed to save taxonomy item'));
    } finally {
      this.saving.set(false);
    }
  }

  async toggleActive(item: TaxonomyItemDto): Promise<void> {
    try {
      await firstValueFrom(this.api.setTaxonomyItemActive(item.groupKey, item.id, !item.isActive));
      await this.store.loadAll(true);
      this.fb.ok(`${item.code} ${!item.isActive ? 'activated' : 'deactivated'}`);
    } catch (e) {
      this.fb.error(this.fb.extractError(e, 'Failed to toggle active state'));
    }
  }

  async deleteItem(item: TaxonomyItemDto): Promise<void> {
    const ok = await this.fb.confirm({
      title: 'Delete custom taxonomy item?',
      message: `Delete "${item.displayNameEn}" (${item.code})? Historical clips keep their stored code string.`,
      confirmLabel: 'Delete',
      danger: true,
    });
    if (!ok) return;

    try {
      await firstValueFrom(this.api.deleteTaxonomyItem(item.groupKey, item.id));
      await this.store.loadAll(true);
      this.fb.ok(`Deleted ${item.code}`);
    } catch (e) {
      this.fb.error(this.fb.extractError(e, 'Failed to delete item'));
    }
  }

  async syncDefaults(): Promise<void> {
    try {
      const res = await firstValueFrom(this.api.seedTaxonomyDefaults());
      await this.store.loadAll(true);
      this.fb.ok(`Synced defaults: ${res.addedCount} added, ${res.existingCount} already present`);
    } catch (e) {
      this.fb.error(this.fb.extractError(e, 'Failed to sync defaults'));
    }
  }

  async exportPack(): Promise<void> {
    try {
      const pack = await firstValueFrom(this.api.exportTaxonomies());
      const blob = new Blob([JSON.stringify(pack, null, 2)], { type: 'application/json' });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = 'comfy-taxonomies.json';
      a.click();
      URL.revokeObjectURL(url);
    } catch (e) {
      this.fb.error(this.fb.extractError(e, 'Failed to export taxonomies'));
    }
  }

  async onImportFile(ev: Event): Promise<void> {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;

    try {
      const text = await file.text();
      const parsed = JSON.parse(text) as { items?: unknown[] };
      const items = Array.isArray(parsed) ? parsed : (parsed.items ?? []);
      const res = await firstValueFrom(this.api.importTaxonomies(items, false));
      await this.store.loadAll(true);
      this.fb.ok(`Imported: ${res.createdCount} created, ${res.skippedCount} skipped`);
    } catch (e) {
      this.fb.error(this.fb.extractError(e, 'Invalid taxonomy JSON pack'));
    }
  }
}
