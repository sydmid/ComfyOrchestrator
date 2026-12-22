import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, HostListener, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  MaterialCategory,
  MaterialKit,
  ReelRecipe,
  ShotArchetype,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { TaxonomyStoreService } from '../../core/taxonomy-store.service';

@Component({
  selector: 'app-material-kits-page',
  standalone: true,
  imports: [FormsModule, DecimalPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="kits-page">
      <div class="list-header card">
        <div>
          <h2>Material Kits ({{ filteredKits().length }}@if (filteredKits().length !== kits().length) { / {{ kits().length }} })</h2>
          <span class="muted">12 shot archetypes · 5 rotating 15s Reel recipes</span>
        </div>
        <div class="header-controls">
          <button type="button" class="btn sm primary" data-testid="new-kit-btn" (click)="openNewDrawer()">+ New Material Kit</button>
          <button type="button" class="btn sm" data-testid="open-csv-modal-btn" (click)="openCsvModal()">Import CSV</button>
          <div class="tpl-picker">
            <label for="kit-tpl-select">T2V Template</label>
            <select id="kit-tpl-select" data-testid="kit-tpl-select" class="input sm-w" [ngModel]="selectedTemplateId()" (ngModelChange)="selectedTemplateId.set($event)">
              @for (t of t2vTemplates(); track t.id) {
                <option [value]="t.id">{{ t.displayName }} (v{{ t.version }})</option>
              }
            </select>
          </div>
          <div class="tpl-picker">
            <label for="kit-i2v-tpl-select">I2V Template</label>
            <select id="kit-i2v-tpl-select" data-testid="kit-i2v-tpl-select" class="input sm-w" [ngModel]="selectedI2vTemplateId()" (ngModelChange)="selectedI2vTemplateId.set($event)">
              <option value="">(None / T2V only)</option>
              @for (t of i2vTemplates(); track t.id) {
                <option [value]="t.id">{{ t.displayName }} (v{{ t.version }})</option>
              }
            </select>
          </div>
        </div>
      </div>

      <div class="filter-bar card">
        <input
          class="input filter-search"
          type="search"
          dir="auto"
          data-testid="kit-search-input"
          aria-label="Search material kits"
          [ngModel]="searchQuery()"
          (ngModelChange)="searchQuery.set($event)"
          placeholder="Search kits (EN / FA)..." />
        <select class="input sm-w" aria-label="Filter by category" data-testid="kit-category-filter" [ngModel]="categoryFilter()" (ngModelChange)="categoryFilter.set($event)">
          <option value="">All Categories</option>
          @for (c of categories(); track c.value) {
            <option [value]="c.value">{{ c.label }}</option>
          }
        </select>
        <select class="input sm-w" aria-label="Filter by readiness" data-testid="kit-readiness-filter" [ngModel]="readinessFilter()" (ngModelChange)="readinessFilter.set($event)">
          <option value="all">All Readiness</option>
          <option value="missing">Missing Shots</option>
          <option value="ready">Reel Ready (&ge;1 clip)</option>
        </select>
        <div class="arch-legend" aria-label="Archetype pill legend">
          <span class="legend-item"><span class="legend-swatch req"></span>Required by recipe</span>
          <span class="legend-item"><span class="legend-swatch ready"></span>Clip ready</span>
          <span class="legend-item"><span class="legend-swatch i2v"></span>I2V photo bound</span>
        </div>
      </div>

      @if (msg()) {
        <div class="badge ok" data-testid="kit-msg">{{ msg() }}</div>
      }
      @if (err()) {
        <div class="badge err" data-testid="kit-err">{{ err() }}</div>
      }

      <section class="kits-list">

        @if (selectedKitIds().length > 0) {
          <div class="card overnight-bar" data-testid="overnight-bar">
            <div class="overnight-left">
              <span class="badge accent">{{ selectedKitIds().length }} kit(s) selected</span>
              <label for="bulk-max-jobs">Max Jobs Cap</label>
              <input id="bulk-max-jobs" type="number" class="input cap-input" min="1" max="500" [ngModel]="bulkMaxJobs()" (ngModelChange)="bulkMaxJobs.set(+$event)" />
              <span class="muted">Est. RTX 3080 Ti runtime: ~{{ estimatedHours() | number:'1.1-1' }}h ({{ estimatedJobs() }} jobs × 2.4m)</span>
            </div>
            <div class="overnight-right">
              <button type="button" class="btn sm primary" data-testid="queue-overnight-btn" [disabled]="!selectedTemplateId()" (click)="queueOvernightBatch()">
                Queue Overnight Batch
              </button>
              <button type="button" class="btn sm" (click)="selectedKitIds.set([])">Clear</button>
            </div>
          </div>
        }

        @if (kits().length === 0) {
          <div class="card empty">
            No Material Kits yet.
            <button type="button" class="btn sm primary" (click)="openNewDrawer()">+ New Material Kit</button>
            or click <strong>Import CSV</strong> for bulk catalog import.
          </div>
        } @else if (filteredKits().length === 0) {
          <div class="card empty">No Material Kits match your current filters.</div>
        } @else {
          @for (kit of filteredKits(); track kit.id) {
            <article class="card kit-card" [attr.data-testid]="'kit-card-' + kit.id">
              <div class="kit-head">
                <div class="kit-head-main">
                  <div class="kit-title">
                    <input type="checkbox" [checked]="isKitSelected(kit.id)" (change)="toggleKitSelect(kit.id)" aria-label="Select kit for batch" />
                    <strong>{{ kit.nameEn }}</strong>
                    @if (kit.nameFa) {
                      <span class="fa-title" dir="rtl">{{ kit.nameFa }}</span>
                    }
                    <span class="badge">{{ kit.category }}</span>
                    <span class="badge">{{ kit.coveredArchetypes }}/{{ kit.totalArchetypes }} archetypes · {{ kit.totalClips }} clips</span>
                  </div>
                  @if (kit.sellingPoints.length > 0) {
                    <div class="selling-points" dir="rtl">
                      @for (sp of kit.sellingPoints; track sp) {
                        <span class="badge">{{ sp }}</span>
                      }
                    </div>
                  }
                </div>
                <div class="kit-head-btns">
                  <button type="button" class="btn sm" (click)="startEdit(kit)">Edit</button>
                  <button type="button" class="btn sm danger" (click)="deleteKit(kit.id)">Delete</button>
                </div>
              </div>

              <!-- 12-Archetype Readiness Pill Bar (highlights active recipe's required archetypes) -->
              <div class="arch-bar" data-testid="archetype-bar">
                @for (arch of archetypes(); track arch.value) {
                  <div
                    class="arch-pill"
                    [class.ready]="(kit.coverage[arch.value] || 0) > 0"
                    [class.required]="isArchetypeRequiredForKit(kit, arch.value)"
                    [class.i2v-ready]="isI2vReady(kit, arch.value)">
                    <span class="arch-name">{{ arch.shortLabel }}</span>
                    @if (isI2vReady(kit, arch.value)) {
                      <span class="i2v-dot" data-testid="i2v-ready-badge" title="Showroom photo bound for I2V">I2V</span>
                    }
                    <span class="arch-count">{{ kit.coverage[arch.value] || 0 }}</span>
                  </div>
                }
              </div>

              <!-- Swatch Uploader + Recipe + Actions -->
              <div class="kit-footer">
                <div class="upload-inline">
                  <select class="input sm-w" aria-label="Suggested archetype" [ngModel]="getUploadArchetype(kit.id)" (ngModelChange)="setUploadArchetype(kit.id, $event)">
                    @for (arch of archetypes(); track arch.value) {
                      <option [value]="arch.value">{{ arch.label }}</option>
                    }
                  </select>
                  <label class="btn sm">
                    + Upload Swatch
                    <input type="file" hidden accept="image/*,video/*" (change)="uploadToKit(kit.id, $event)" />
                  </label>
                </div>

                <div class="kit-actions">
                  <select
                    class="input recipe-select"
                    aria-label="Reel recipe"
                    [attr.data-testid]="'kit-recipe-' + kit.id"
                    [ngModel]="recipeForKit(kit)"
                    (ngModelChange)="setRecipeForKit(kit.id, $event)">
                    @for (r of recipes(); track r.id) {
                      <option [value]="r.id">{{ r.name }}</option>
                    }
                  </select>
                  <button
                    type="button"
                    class="btn sm"
                    data-testid="queue-missing-btn"
                    [disabled]="!selectedTemplateId()"
                    (click)="queueMissing(kit)">
                    Queue Missing Shots
                  </button>
                  <a
                    class="btn sm"
                    [attr.data-testid]="'mk-open-pipeline-btn'"
                    [routerLink]="['/node-editor']"
                    [queryParams]="{ scope: 'reels', materialKitId: kit.id }">
                    ◆ Open Pipeline
                  </a>
                  <button
                    type="button"
                    class="btn sm primary"
                    data-testid="auto-draft-reel-btn"
                    [disabled]="kit.totalClips === 0"
                    (click)="autoDraftReel(kit)">
                    Auto-Draft 15s Reel
                  </button>
                </div>
              </div>
            </article>
          }
        }
      </section>
    </div>

    <!-- Create / Edit Kit Slide-Over Drawer -->
    @if (drawerOpen()) {
      <div class="drawer-backdrop" (click)="closeDrawer()">
        <aside class="card drawer-panel" role="dialog" aria-modal="true" aria-labelledby="kit-drawer-title" data-testid="kit-form-drawer" (click)="$event.stopPropagation()">
          <div class="drawer-head">
            <h2 id="kit-drawer-title">{{ editingId() ? 'Edit Material Kit' : 'New Material Kit' }}</h2>
            <button type="button" class="btn sm" aria-label="Close drawer" (click)="closeDrawer()">✕</button>
          </div>

          <div class="field">
            <label for="kit-name-en">Material Name (EN)</label>
            <input id="kit-name-en" class="input" data-testid="kit-name-en" [ngModel]="nameEn()" (ngModelChange)="nameEn.set($event)" placeholder="Calacatta Gold Quartz" />
          </div>

          <div class="field">
            <label for="kit-name-fa">Material Name (FA)</label>
            <input id="kit-name-fa" class="input rtl-input" dir="auto" data-testid="kit-name-fa" [ngModel]="nameFa()" (ngModelChange)="nameFa.set($event)" placeholder="کوارتز کالاکاتا گلد" />
          </div>

          <div class="two-col">
            <div class="field">
              <label for="kit-category">Category</label>
              <select id="kit-category" class="input" data-testid="kit-category" [ngModel]="category()" (ngModelChange)="category.set($event)">
                @for (c of categories(); track c.value) {
                  <option [value]="c.value">{{ c.label }}</option>
                }
              </select>
            </div>
            <div class="field">
              <label for="kit-pref-recipe">Preferred Recipe</label>
              <select id="kit-pref-recipe" class="input" data-testid="kit-pref-recipe" [ngModel]="preferredRecipeId()" (ngModelChange)="preferredRecipeId.set($event)">
                <option value="">(Default: Discovery)</option>
                @for (r of recipes(); track r.id) {
                  <option [value]="r.id">{{ r.name }}</option>
                }
              </select>
            </div>
          </div>

          <details class="claims-box" open>
            <summary>Semantic Farsi Claims (Beat-Aligned)</summary>
            <div class="claims-fields">
              <div class="field">
                <label for="claim-hook">Hook Claim (HookMacro / Reveal)</label>
                <input id="claim-hook" class="input rtl-input" dir="auto" [ngModel]="hookClaimFa()" (ngModelChange)="hookClaimFa.set($event)" placeholder="این متریال با بقیه فرق داره..." />
              </div>
              <div class="field">
                <label for="claim-durability">Durability Claim (Edge / Torture)</label>
                <input id="claim-durability" class="input rtl-input" dir="auto" [ngModel]="durabilityClaimFa()" (ngModelChange)="durabilityClaimFa.set($event)" placeholder="ضد خش، مقاوم در برابر حرارت..." />
              </div>
              <div class="field">
                <label for="claim-usecase">Use-Case Claim (POV / DetailInstall)</label>
                <input id="claim-usecase" class="input rtl-input" dir="auto" [ngModel]="useCaseClaimFa()" (ngModelChange)="useCaseClaimFa.set($event)" placeholder="ایده‌آل برای کابینت، کمد و پارتیشن..." />
              </div>
              <div class="field">
                <label for="claim-luxury">Luxury Claim (HeroLuxury / BeforeAfter)</label>
                <input id="claim-luxury" class="input rtl-input" dir="auto" [ngModel]="luxuryClaimFa()" (ngModelChange)="luxuryClaimFa.set($event)" placeholder="جلوه لوکس برای لابی و فضاهای مدرن..." />
              </div>
              <div class="field">
                <label for="claim-compare">Comparison Claim (Compare / SwatchGrid)</label>
                <input id="claim-compare" class="input rtl-input" dir="auto" [ngModel]="comparisonClaimFa()" (ngModelChange)="comparisonClaimFa.set($event)" placeholder="تفاوت شفافیت و ضخامت با نمونه معمولی..." />
              </div>
            </div>
          </details>

          <div class="field">
            <label for="kit-selling-points">Fallback Selling Points (one per line)</label>
            <textarea id="kit-selling-points" class="input rtl-input" dir="auto" rows="3" data-testid="kit-selling-points" [ngModel]="sellingPointsText()" (ngModelChange)="sellingPointsText.set($event)" placeholder="ضد خش و ضد لک&#10;مقاوم در برابر حرارت&#10;نصب بدون درز"></textarea>
          </div>

          <div class="field">
            <label for="kit-cta-fa">CTA Text (FA)</label>
            <input id="kit-cta-fa" class="input rtl-input" dir="auto" data-testid="kit-cta-fa" [ngModel]="ctaTextFa()" (ngModelChange)="ctaTextFa.set($event)" placeholder="برای استعلام قیمت پیام بدید" />
          </div>

          <div class="form-actions">
            <button type="button" class="btn primary" data-testid="kit-save-btn" [disabled]="saving()" (click)="saveKit()">
              {{ editingId() ? 'Update Kit' : 'Create Kit' }}
            </button>
            <button type="button" class="btn" (click)="closeDrawer()">Cancel</button>
          </div>
        </aside>
      </div>
    }

    <!-- Import CSV Modal -->
    @if (showCsvModal()) {
      <div class="modal-backdrop" (click)="showCsvModal.set(false)">
        <div class="card modal-dialog" data-testid="csv-import-modal" (click)="$event.stopPropagation()">
          <div class="modal-head">
            <h3>Bulk Import Material Kits (UTF-8 CSV)</h3>
            <button type="button" class="btn sm" aria-label="Close CSV import modal ✕" (click)="showCsvModal.set(false)">✕</button>
          </div>
          <p class="muted">
            Upserts up to 300+ products idempotently by slug with Persian Farsi claims, category, and preferred Reel recipe.
          </p>
          <div class="modal-actions">
            <a class="btn sm" href="/api/material-kits/import-template.csv" download="material-kits-template.csv">
              Download Template (.csv)
            </a>
            <label class="btn sm primary">
              Choose CSV File
              <input type="file" hidden accept=".csv,text/csv" data-testid="csv-file-input" (change)="onCsvSelected($event)" />
            </label>
          </div>
          @if (csvSummary()) {
            <div class="badge ok" data-testid="csv-import-summary">{{ csvSummary() }}</div>
          }
          @if (csvError()) {
            <div class="badge err" data-testid="csv-import-error">{{ csvError() }}</div>
          }
        </div>
      </div>
    }
  `,
  styles: [`
    .kits-page { display: flex; flex-direction: column; gap: 12px; }
    .filter-bar { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .filter-search { flex: 1; min-width: 200px; }
    .arch-legend { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; font-size: 11px; color: var(--muted); margin-left: auto; }
    .legend-item { display: inline-flex; align-items: center; gap: 5px; }
    .legend-swatch {
      width: 12px; height: 12px; border-radius: 4px; border: 1px solid var(--border); background: var(--bg);
      &.req { border-color: rgba(99, 102, 241, 0.8); }
      &.ready { border-color: rgba(34, 197, 94, 0.65); background: rgba(34, 197, 94, 0.25); }
      &.i2v { box-shadow: inset 0 0 0 1px rgba(56, 189, 248, 0.7); border-color: rgba(56, 189, 248, 0.7); }
    }
    .drawer-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.65); z-index: 85;
      display: flex; justify-content: flex-end;
    }
    .drawer-panel {
      width: min(440px, 100vw); height: 100%; border-radius: 0; border-right: 0;
      overflow-y: auto; display: flex; flex-direction: column; gap: 10px; padding: 18px;
    }
    .drawer-head { display: flex; justify-content: space-between; align-items: center; }
    h2, h3 { margin: 0; font-size: 16px; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .claims-box { border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; background: var(--bg); }
    .claims-box summary { cursor: pointer; font-size: 12px; font-weight: 600; color: var(--muted); }
    .claims-fields { display: flex; flex-direction: column; gap: 8px; margin-top: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; }
    label { font-size: 12px; color: var(--muted); font-weight: 600; }
    .rtl-input { text-align: right; }
    .form-actions { display: flex; gap: 8px; }
    .kits-list { display: flex; flex-direction: column; gap: 12px; }
    .list-header { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .header-controls { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .muted { font-size: 12px; color: var(--muted); }
    .tpl-picker { display: flex; align-items: center; gap: 8px; }
    .sm-w { width: 190px; }
    .recipe-select { width: 185px; }
    .cap-input { width: 76px; }
    .overnight-bar { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; border-color: var(--accent); }
    .overnight-left, .overnight-right { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .kit-card { display: flex; flex-direction: column; gap: 12px; }
    .kit-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
    .kit-head-main { flex: 1; min-width: 0; }
    .kit-title { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .fa-title { color: var(--accent); font-weight: 600; font-size: 14px; }
    .selling-points { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 6px; }
    .kit-head-btns { display: flex; gap: 6px; }
    .arch-bar { display: grid; grid-template-columns: repeat(6, 1fr); gap: 6px; }
    @media (max-width: 640px) { .arch-bar { grid-template-columns: repeat(3, 1fr); } }
    .arch-pill {
      display: flex; justify-content: space-between; align-items: center; gap: 4px; padding: 5px 8px;
      border-radius: 8px; border: 1px solid var(--border); background: var(--bg); font-size: 11px;
      &.required { border-color: rgba(99, 102, 241, 0.7); }
      &.ready { border-color: rgba(34, 197, 94, 0.65); background: rgba(34, 197, 94, 0.14); }
      &.i2v-ready { box-shadow: inset 0 0 0 1px rgba(56, 189, 248, 0.45); }
    }
    .i2v-dot {
      font-size: 9px; font-weight: 700; padding: 1px 4px; border-radius: 4px;
      background: rgba(56, 189, 248, 0.2); color: #38bdf8; border: 1px solid rgba(56, 189, 248, 0.45);
    }
    .arch-name { font-weight: 600; }
    .arch-count { color: var(--muted); font-size: 11px; }
    .kit-footer { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; }
    .upload-inline, .kit-actions { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .empty { text-align: center; padding: 32px; color: var(--muted); }
    .modal-backdrop { position: fixed; inset: 0; background: rgba(0,0,0,0.72); z-index: 90; display: grid; place-items: center; padding: 16px; }
    .modal-dialog { width: min(520px, 100%); display: flex; flex-direction: column; gap: 12px; }
    .modal-head { display: flex; justify-content: space-between; align-items: center; }
    .modal-actions { display: flex; gap: 8px; flex-wrap: wrap; }
  `],
})
export class MaterialKitsPage implements OnInit {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly taxonomies = inject(TaxonomyStoreService);
  private readonly router = inject(Router);

  readonly archetypes = this.taxonomies.activeShotArchetypes;
  readonly categories = this.taxonomies.activeMaterialCategories;
  readonly kits = signal<MaterialKit[]>([]);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly recipes = signal<ReelRecipe[]>([]);
  readonly selectedTemplateId = signal('');
  readonly selectedI2vTemplateId = signal('');
  readonly kitRecipeMap = signal<Record<string, string>>({});

  readonly editingId = signal<string | null>(null);
  readonly nameEn = signal('');
  readonly nameFa = signal('');
  readonly category = signal<MaterialCategory>('Other');
  readonly preferredRecipeId = signal('');
  readonly hookClaimFa = signal('');
  readonly durabilityClaimFa = signal('');
  readonly useCaseClaimFa = signal('');
  readonly luxuryClaimFa = signal('');
  readonly comparisonClaimFa = signal('');
  readonly sellingPointsText = signal('');
  readonly ctaTextFa = signal('');
  readonly uploadArchetypes = signal<Record<string, ShotArchetype>>({});

  readonly selectedKitIds = signal<string[]>([]);
  readonly bulkMaxJobs = signal(60);
  readonly drawerOpen = signal(false);
  readonly searchQuery = signal('');
  readonly categoryFilter = signal('');
  readonly readinessFilter = signal<'all' | 'missing' | 'ready'>('all');
  readonly showCsvModal = signal(false);
  readonly csvSummary = signal('');
  readonly csvError = signal('');

  readonly saving = signal(false);
  readonly msg = signal('');
  readonly err = signal('');

  readonly t2vTemplates = computed(() => {
    const t2v = this.templates().filter(t => t.kind !== 'i2v');
    return t2v.length > 0 ? t2v : this.templates();
  });
  readonly i2vTemplates = computed(() =>
    this.templates().filter(t => t.kind === 'i2v')
  );
  readonly filteredKits = computed(() => {
    const q = this.searchQuery().trim().toLowerCase();
    const cat = this.categoryFilter();
    const ready = this.readinessFilter();
    return this.kits().filter(k => {
      if (cat && k.category !== cat) return false;
      if (ready === 'missing' && k.coveredArchetypes >= k.totalArchetypes) return false;
      if (ready === 'ready' && k.totalClips === 0) return false;
      if (q) {
        const hay = `${k.nameEn} ${k.nameFa ?? ''} ${k.slug}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });
  });

  readonly estimatedJobs = computed(() => Math.min(this.bulkMaxJobs(), this.selectedKitIds().length * 6));
  readonly estimatedHours = computed(() => (this.estimatedJobs() * 2.4) / 60);

  ngOnInit(): void {
    this.loadKits();
    this.api.getTemplates(true).subscribe(list => {
      this.templates.set(list);
      const t2v = this.t2vTemplates();
      if (t2v.length > 0) this.selectedTemplateId.set(t2v[0].id);
    });
    this.api.getReelRecipes().subscribe(list => this.recipes.set(list));
  }

  openNewDrawer(): void {
    this.resetForm();
    this.drawerOpen.set(true);
  }

  closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    if (this.drawerOpen()) this.closeDrawer();
    else if (this.showCsvModal()) this.showCsvModal.set(false);
  }

  loadKits(): void {
    this.api.getMaterialKits().subscribe(list => this.kits.set(list));
  }

  recipeForKit(kit: MaterialKit): string {
    return this.kitRecipeMap()[kit.id] ?? kit.preferredRecipeId ?? 'discovery';
  }

  setRecipeForKit(kitId: string, recipeId: string): void {
    this.kitRecipeMap.update(m => ({ ...m, [kitId]: recipeId }));
  }

  isArchetypeRequiredForKit(kit: MaterialKit, arch: ShotArchetype): boolean {
    const rid = this.recipeForKit(kit);
    const recipe = this.recipes().find(r => r.id === rid);
    return recipe ? recipe.steps.some(s => s.archetype === arch) : false;
  }

  isKitSelected(id: string): boolean {
    return this.selectedKitIds().includes(id);
  }

  toggleKitSelect(id: string): void {
    this.selectedKitIds.update(cur => cur.includes(id) ? cur.filter(x => x !== id) : [...cur, id]);
  }

  saveKit(): void {
    this.msg.set('');
    this.err.set('');
    if (!this.nameEn().trim()) {
      this.err.set('Material Name (EN) is required.');
      return;
    }

    const sellingPoints = this.sellingPointsText()
      .split(/\r?\n/)
      .map(s => s.trim())
      .filter(Boolean);

    this.saving.set(true);
    const body = {
      nameEn: this.nameEn().trim(),
      nameFa: this.nameFa().trim(),
      category: this.category(),
      preferredRecipeId: this.preferredRecipeId() || undefined,
      hookClaimFa: this.hookClaimFa().trim() || undefined,
      durabilityClaimFa: this.durabilityClaimFa().trim() || undefined,
      useCaseClaimFa: this.useCaseClaimFa().trim() || undefined,
      luxuryClaimFa: this.luxuryClaimFa().trim() || undefined,
      comparisonClaimFa: this.comparisonClaimFa().trim() || undefined,
      sellingPoints,
      ctaTextFa: this.ctaTextFa().trim() || undefined,
      defaultAspectRatio: '9:16',
    };

    const obs = this.editingId()
      ? this.api.updateMaterialKit(this.editingId()!, body)
      : this.api.createMaterialKit(body);

    obs.subscribe({
      next: () => {
        this.saving.set(false);
        this.msg.set(this.editingId() ? 'Kit updated' : 'Kit created');
        this.resetForm(false);
        this.drawerOpen.set(false);
        this.loadKits();
      },
      error: e => {
        this.saving.set(false);
        this.err.set(e?.error?.error ?? 'Failed to save kit');
      },
    });
  }

  startEdit(kit: MaterialKit): void {
    this.editingId.set(kit.id);
    this.nameEn.set(kit.nameEn);
    this.nameFa.set(kit.nameFa);
    this.category.set(kit.category ?? 'Other');
    this.preferredRecipeId.set(kit.preferredRecipeId ?? '');
    this.hookClaimFa.set(kit.hookClaimFa ?? '');
    this.durabilityClaimFa.set(kit.durabilityClaimFa ?? '');
    this.useCaseClaimFa.set(kit.useCaseClaimFa ?? '');
    this.luxuryClaimFa.set(kit.luxuryClaimFa ?? '');
    this.comparisonClaimFa.set(kit.comparisonClaimFa ?? '');
    this.sellingPointsText.set(kit.sellingPoints.join('\n'));
    this.ctaTextFa.set(kit.ctaTextFa ?? '');
    this.msg.set('');
    this.err.set('');
    this.drawerOpen.set(true);
  }

  resetForm(clearMsg = true): void {
    this.editingId.set(null);
    this.nameEn.set('');
    this.nameFa.set('');
    this.category.set('Other');
    this.preferredRecipeId.set('');
    this.hookClaimFa.set('');
    this.durabilityClaimFa.set('');
    this.useCaseClaimFa.set('');
    this.luxuryClaimFa.set('');
    this.comparisonClaimFa.set('');
    this.sellingPointsText.set('');
    this.ctaTextFa.set('');
    if (clearMsg) {
      this.msg.set('');
      this.err.set('');
    }
  }

  async deleteKit(id: string): Promise<void> {
    const kit = this.kits().find(k => k.id === id);
    const ok = await this.fb.confirm({
      title: 'Delete Material Kit?',
      message: `Permanently delete "${kit?.nameEn ?? 'this Material Kit'}"? Existing generated clips will remain in Gallery.`,
      confirmLabel: 'Delete',
      danger: true,
    });
    if (!ok) return;
    this.api.deleteMaterialKit(id).subscribe({
      next: () => {
        this.fb.ok('Material Kit deleted');
        this.loadKits();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete Material Kit')),
    });
  }

  getUploadArchetype(kitId: string): ShotArchetype {
    return this.uploadArchetypes()[kitId] ?? 'HookMacro';
  }

  setUploadArchetype(kitId: string, arch: ShotArchetype): void {
    this.uploadArchetypes.update(map => ({ ...map, [kitId]: arch }));
  }

  uploadToKit(kitId: string, ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    const arch = this.getUploadArchetype(kitId);
    this.api.uploadAsset(file, { materialKitId: kitId, suggestedArchetype: arch }).subscribe({
      next: () => {
        this.msg.set(`Uploaded ${file.name} (${arch})`);
        this.loadKits();
      },
      error: e => this.err.set(e?.error?.error ?? 'Upload failed'),
    });
    input.value = '';
  }

  isI2vReady(kit: MaterialKit, arch: ShotArchetype): boolean {
    return (kit.i2vReadyArchetypes ?? []).includes(arch);
  }

  queueMissing(kit: MaterialKit): void {
    if (!this.selectedTemplateId()) return;
    this.msg.set('');
    this.err.set('');
    const recipeId = this.recipeForKit(kit);
    this.api.enqueueMaterialKit(kit.id, {
      workflowTemplateId: this.selectedTemplateId(),
      i2vTemplateId: this.selectedI2vTemplateId() || undefined,
      i2vFallbackToAnyKitImage: true,
      seedsPerArchetype: 1,
      onlyMissingArchetypes: true,
      recipeId,
    }).subscribe({
      next: res => {
        const i2vCount = res.i2vCount ?? 0;
        const t2vCount = res.t2vCount ?? 0;
        const i2vNote = i2vCount > 0 ? ` [${i2vCount} I2V, ${t2vCount} T2V]` : '';
        this.msg.set(`Queued ${res.enqueuedCount} missing shot(s) for ${kit.nameEn} (${recipeId})${i2vNote}`);
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to enqueue shots'),
    });
  }

  queueOvernightBatch(): void {
    if (!this.selectedTemplateId() || this.selectedKitIds().length === 0) return;
    this.msg.set('');
    this.err.set('');
    this.api.enqueueBulkMaterialKits({
      kitIds: this.selectedKitIds(),
      workflowTemplateId: this.selectedTemplateId(),
      i2vTemplateId: this.selectedI2vTemplateId() || undefined,
      i2vFallbackToAnyKitImage: true,
      seedsPerArchetype: 1,
      maxTotalJobs: Math.max(1, this.bulkMaxJobs()),
      onlyMissingArchetypes: true,
    }).subscribe({
      next: res => {
        this.msg.set(`Overnight batch queued: ${res.enqueuedCount} jobs${res.cappedByLimit ? ' (capped by limit)' : ''}`);
        this.selectedKitIds.set([]);
      },
      error: e => this.err.set(e?.error?.error ?? 'Bulk enqueue failed'),
    });
  }

  autoDraftReel(kit: MaterialKit): void {
    this.err.set('');
    const recipeId = this.recipeForKit(kit);
    this.api.autoDraftReel({ materialKitId: kit.id, targetDurationSec: 15.0, recipeId }).subscribe({
      next: reel => {
        this.router.navigate(['/reels', reel.id]);
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to auto-draft reel'),
    });
  }

  openCsvModal(): void {
    this.csvSummary.set('');
    this.csvError.set('');
    this.showCsvModal.set(true);
  }

  onCsvSelected(ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.csvSummary.set('');
    this.csvError.set('');
    this.api.importMaterialKitsCsv(file).subscribe({
      next: res => {
        const warn = res.errors?.length ? ` (${res.errors.length} warning(s))` : '';
        this.csvSummary.set(`Created ${res.createdCount}, updated ${res.updatedCount}, skipped ${res.skippedCount}${warn}`);
        this.loadKits();
      },
      error: e => this.csvError.set(e?.error?.error ?? 'CSV import failed'),
    });
    input.value = '';
  }
}
