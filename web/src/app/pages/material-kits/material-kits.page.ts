import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { MaterialKit, SHOT_ARCHETYPES, ShotArchetype, WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';

@Component({
  selector: 'app-material-kits-page',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="kits-layout">
      <!-- Create / Edit Kit Panel -->
      <section class="card form-panel">
        <h2>{{ editingId() ? 'Edit Material Kit' : 'New Material Kit' }}</h2>

        <div class="field">
          <label for="kit-name-en">Material Name (EN)</label>
          <input id="kit-name-en" class="input" data-testid="kit-name-en" [ngModel]="nameEn()" (ngModelChange)="nameEn.set($event)" placeholder="Calacatta Gold Quartz" />
        </div>

        <div class="field">
          <label for="kit-name-fa">Material Name (FA)</label>
          <input id="kit-name-fa" class="input rtl-input" dir="rtl" data-testid="kit-name-fa" [ngModel]="nameFa()" (ngModelChange)="nameFa.set($event)" placeholder="کوارتز کالاکاتا گلد" />
        </div>

        <div class="field">
          <label for="kit-selling-points">Selling Points (one per line, Farsi/EN)</label>
          <textarea id="kit-selling-points" class="input rtl-input" dir="rtl" rows="4" data-testid="kit-selling-points" [ngModel]="sellingPointsText()" (ngModelChange)="sellingPointsText.set($event)" placeholder="ضد خش و ضد لک&#10;مقاوم در برابر حرارت&#10;نصب بدون درز"></textarea>
        </div>

        <div class="field">
          <label for="kit-cta-fa">CTA Text (FA)</label>
          <input id="kit-cta-fa" class="input rtl-input" dir="rtl" data-testid="kit-cta-fa" [ngModel]="ctaTextFa()" (ngModelChange)="ctaTextFa.set($event)" placeholder="برای استعلام قیمت پیام بدید" />
        </div>

        <div class="form-actions">
          <button type="button" class="btn primary" data-testid="kit-save-btn" [disabled]="saving()" (click)="saveKit()">
            {{ editingId() ? 'Update Kit' : 'Create Kit' }}
          </button>
          @if (editingId()) {
            <button type="button" class="btn" (click)="resetForm()">Cancel</button>
          }
        </div>

        @if (msg()) {
          <div class="badge ok" data-testid="kit-msg">{{ msg() }}</div>
        }
        @if (err()) {
          <div class="badge err">{{ err() }}</div>
        }
      </section>

      <!-- Kits List -->
      <section class="kits-list">
        <div class="list-header card">
          <div>
            <h2>Material Kits ({{ kits().length }})</h2>
            <span class="muted">Each kit tracks 6 modular Instagram Reel shot archetypes (Hook → Hero → POV → Edge → Swatch → Closer)</span>
          </div>
          <div class="tpl-picker">
            <label for="kit-tpl-select">Batch Template</label>
            <select id="kit-tpl-select" class="input sm-w" [ngModel]="selectedTemplateId()" (ngModelChange)="selectedTemplateId.set($event)">
              @for (t of templates(); track t.id) {
                <option [value]="t.id">{{ t.displayName }} (v{{ t.version }})</option>
              }
            </select>
          </div>
        </div>

        @if (kits().length === 0) {
          <div class="card empty">No Material Kits yet. Create one on the left to start producing 15s Reels.</div>
        } @else {
          @for (kit of kits(); track kit.id) {
            <article class="card kit-card" [attr.data-testid]="'kit-card-' + kit.id">
              <div class="kit-head">
                <div>
                  <div class="kit-title">
                    <strong>{{ kit.nameEn }}</strong>
                    @if (kit.nameFa) {
                      <span class="fa-title" dir="rtl">{{ kit.nameFa }}</span>
                    }
                    <span class="badge">{{ kit.coveredArchetypes }}/{{ kit.totalArchetypes }} archetypes · {{ kit.totalClips }} clips · {{ kit.assetCount }} assets</span>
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

              <!-- 6-Archetype Readiness Pill Bar -->
              <div class="arch-bar" data-testid="archetype-bar">
                @for (arch of archetypes; track arch.value) {
                  <div class="arch-pill" [class.ready]="(kit.coverage[arch.value] || 0) > 0">
                    <span class="arch-name">{{ arch.shortLabel }}</span>
                    <span class="arch-count">{{ kit.coverage[arch.value] || 0 }}</span>
                  </div>
                }
              </div>

              <!-- Swatch Uploader + Actions -->
              <div class="kit-footer">
                <div class="upload-inline">
                  <select class="input sm-w" aria-label="Suggested archetype" [ngModel]="uploadArchetype()" (ngModelChange)="uploadArchetype.set($event)">
                    @for (arch of archetypes; track arch.value) {
                      <option [value]="arch.value">{{ arch.label }}</option>
                    }
                  </select>
                  <label class="btn sm">
                    + Upload Swatch
                    <input type="file" hidden accept="image/*,video/*" (change)="uploadToKit(kit.id, $event)" />
                  </label>
                </div>

                <div class="kit-actions">
                  <button
                    type="button"
                    class="btn sm"
                    data-testid="queue-missing-btn"
                    [disabled]="!selectedTemplateId()"
                    (click)="queueMissing(kit)">
                    Queue Missing Shots
                  </button>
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
  `,
  styles: [`
    .kits-layout { display: grid; grid-template-columns: 360px 1fr; gap: 16px; align-items: start; }
    @media (max-width: 980px) { .kits-layout { grid-template-columns: 1fr; } }
    .form-panel { display: flex; flex-direction: column; gap: 10px; }
    h2 { margin: 0; font-size: 16px; }
    .field { display: flex; flex-direction: column; gap: 4px; }
    label { font-size: 12px; color: var(--muted); font-weight: 600; }
    .rtl-input { text-align: right; }
    .form-actions { display: flex; gap: 8px; }
    .kits-list { display: flex; flex-direction: column; gap: 12px; }
    .list-header { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .muted { font-size: 12px; color: var(--muted); }
    .tpl-picker { display: flex; align-items: center; gap: 8px; }
    .sm-w { width: 210px; }
    .kit-card { display: flex; flex-direction: column; gap: 12px; }
    .kit-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
    .kit-title { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .fa-title { color: var(--accent); font-weight: 600; font-size: 14px; }
    .selling-points { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 6px; }
    .kit-head-btns { display: flex; gap: 6px; }
    .arch-bar { display: grid; grid-template-columns: repeat(6, 1fr); gap: 6px; }
    @media (max-width: 640px) { .arch-bar { grid-template-columns: repeat(3, 1fr); } }
    .arch-pill {
      display: flex; justify-content: space-between; align-items: center; padding: 6px 10px;
      border-radius: 8px; border: 1px solid var(--border); background: var(--bg); font-size: 12px;
      &.ready { border-color: rgba(34, 197, 94, 0.55); background: rgba(34, 197, 94, 0.12); }
    }
    .arch-name { font-weight: 600; }
    .arch-count { color: var(--muted); font-size: 11px; }
    .kit-footer { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; }
    .upload-inline, .kit-actions { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .empty { text-align: center; padding: 32px; color: var(--muted); }
  `],
})
export class MaterialKitsPage implements OnInit {
  private readonly api = inject(StudioApiService);
  private readonly router = inject(Router);

  readonly archetypes = SHOT_ARCHETYPES;
  readonly kits = signal<MaterialKit[]>([]);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly selectedTemplateId = signal('');

  readonly editingId = signal<string | null>(null);
  readonly nameEn = signal('');
  readonly nameFa = signal('');
  readonly sellingPointsText = signal('');
  readonly ctaTextFa = signal('');
  readonly uploadArchetype = signal<ShotArchetype>('HookMacro');

  readonly saving = signal(false);
  readonly msg = signal('');
  readonly err = signal('');

  ngOnInit(): void {
    this.loadKits();
    this.api.getTemplates(true).subscribe(list => {
      this.templates.set(list);
      if (list.length > 0) this.selectedTemplateId.set(list[0].id);
    });
  }

  loadKits(): void {
    this.api.getMaterialKits().subscribe(list => this.kits.set(list));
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
    this.sellingPointsText.set(kit.sellingPoints.join('\n'));
    this.ctaTextFa.set(kit.ctaTextFa ?? '');
    this.msg.set('');
    this.err.set('');
  }

  resetForm(clearMsg = true): void {
    this.editingId.set(null);
    this.nameEn.set('');
    this.nameFa.set('');
    this.sellingPointsText.set('');
    this.ctaTextFa.set('');
    if (clearMsg) {
      this.msg.set('');
      this.err.set('');
    }
  }

  deleteKit(id: string): void {
    this.api.deleteMaterialKit(id).subscribe(() => this.loadKits());
  }

  uploadToKit(kitId: string, ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.api.uploadAsset(file, { materialKitId: kitId, suggestedArchetype: this.uploadArchetype() }).subscribe({
      next: () => {
        this.msg.set(`Uploaded ${file.name} (${this.uploadArchetype()})`);
        this.loadKits();
      },
      error: e => this.err.set(e?.error?.error ?? 'Upload failed'),
    });
    input.value = '';
  }

  queueMissing(kit: MaterialKit): void {
    if (!this.selectedTemplateId()) return;
    this.msg.set('');
    this.err.set('');
    this.api.enqueueMaterialKit(kit.id, {
      workflowTemplateId: this.selectedTemplateId(),
      seedsPerArchetype: 1,
      onlyMissingArchetypes: true,
    }).subscribe({
      next: res => {
        this.msg.set(`Queued ${res.enqueuedCount} missing shot(s) for ${kit.nameEn}`);
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to enqueue shots'),
    });
  }

  autoDraftReel(kit: MaterialKit): void {
    this.err.set('');
    this.api.autoDraftReel({ materialKitId: kit.id, targetDurationSec: 15.0 }).subscribe({
      next: reel => {
        this.router.navigate(['/reels', reel.id]);
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to auto-draft reel'),
    });
  }
}
