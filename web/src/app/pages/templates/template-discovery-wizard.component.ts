import {
  ChangeDetectionStrategy,
  Component,
  HostListener,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ServerCatalogResponse, WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import {
  DiscoveryPipelineKind,
  buildDiscoveredTemplateDraft,
  chooseDefaultPipeline,
} from './template-discovery.utils';

@Component({
  selector: 'app-template-discovery-wizard',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (open()) {
      <div class="wiz-backdrop" (click)="closed.emit()">
        <aside
          class="card wiz-drawer"
          role="dialog"
          aria-modal="true"
          aria-labelledby="wiz-title"
          data-testid="template-discovery-wizard"
          (click)="$event.stopPropagation()">
          <div class="head-row">
            <div>
              <h2 id="wiz-title">Discover from Connected ComfyUI</h2>
              @if (catalog(); as cat) {
                <div class="sub-badges">
                  <span class="badge accent">{{ cat.serverMode }}</span>
                  <span class="badge" [class.ok]="!cat.isMockServer" [class.warn]="cat.isMockServer">
                    {{ cat.isMockServer ? 'MockComfy Emulator' : 'Live ComfyUI Catalog' }}
                  </span>
                </div>
              }
            </div>
            <button type="button" class="btn sm" aria-label="Close wizard" (click)="closed.emit()">✕</button>
          </div>

          @if (loading()) {
            <p class="muted">Introspecting <code>/object_info</code> on connected ComfyUI server…</p>
          } @else if (error()) {
            <div class="err-box">{{ error() }}</div>
          } @else if (catalog(); as cat) {
            <div class="field">
              <label for="wiz-pipeline">1. Pipeline Family</label>
              <select
                id="wiz-pipeline"
                class="input"
                data-testid="wiz-pipeline-select"
                [ngModel]="pipeline()"
                (ngModelChange)="pipeline.set($event)">
                @if (cat.detectedPipelines.includes('minimax-h3-t2v') || !cat.isMockServer) {
                  <option value="minimax-h3-t2v">
                    MiniMax H3 Video T2V {{ cat.detectedPipelines.includes('minimax-h3-t2v') ? '(Detected ✓)' : '' }}
                  </option>
                }
                <option value="checkpoint-t2i">
                  Standard Checkpoint Concept Still (T2I) {{ cat.detectedPipelines.includes('checkpoint-t2i') ? '(Detected ✓)' : '' }}
                </option>
                @if (cat.isMockServer || cat.detectedPipelines.includes('mock-t2v')) {
                  <option value="mock-t2v">MockComfy Video Emulator (Detected ✓)</option>
                }
              </select>
            </div>

            @if (pipeline() === 'minimax-h3-t2v') {
              <div class="field">
                <label for="wiz-unet">Detected UNET Model</label>
                @if (cat.unets.length > 0) {
                  <select id="wiz-unet" class="input" data-testid="wiz-unet-select" [ngModel]="unetName()" (ngModelChange)="unetName.set($event)">
                    @for (m of cat.unets; track m) {
                      <option [value]="m">{{ m }}</option>
                    }
                  </select>
                } @else {
                  <input id="wiz-unet" class="input" [ngModel]="unetName()" (ngModelChange)="unetName.set($event)" />
                }
              </div>

              <div class="two-col">
                <div class="field">
                  <label for="wiz-clip">CLIP Encoder</label>
                  @if (cat.clips.length > 0) {
                    <select id="wiz-clip" class="input" [ngModel]="clipName()" (ngModelChange)="clipName.set($event)">
                      @for (c of cat.clips; track c) {
                        <option [value]="c">{{ c }}</option>
                      }
                    </select>
                  } @else {
                    <input id="wiz-clip" class="input" [ngModel]="clipName()" (ngModelChange)="clipName.set($event)" />
                  }
                </div>
                <div class="field">
                  <label for="wiz-vae">Video VAE</label>
                  @if (cat.vaes.length > 0) {
                    <select id="wiz-vae" class="input" [ngModel]="vaeName()" (ngModelChange)="vaeName.set($event)">
                      @for (v of cat.vaes; track v) {
                        <option [value]="v">{{ v }}</option>
                      }
                    </select>
                  } @else {
                    <input id="wiz-vae" class="input" [ngModel]="vaeName()" (ngModelChange)="vaeName.set($event)" />
                  }
                </div>
              </div>
            }

            @if (pipeline() === 'checkpoint-t2i') {
              <div class="field">
                <label for="wiz-ckpt">Detected Checkpoint</label>
                @if (cat.checkpoints.length > 0) {
                  <select id="wiz-ckpt" class="input" [ngModel]="checkpointName()" (ngModelChange)="checkpointName.set($event)">
                    @for (ck of cat.checkpoints; track ck) {
                      <option [value]="ck">{{ ck }}</option>
                    }
                  </select>
                } @else {
                  <input id="wiz-ckpt" class="input" [ngModel]="checkpointName()" (ngModelChange)="checkpointName.set($event)" />
                }
              </div>
            }

            <div class="two-col">
              <div class="field">
                <label for="wiz-aspect">2. Framing Aspect</label>
                <select id="wiz-aspect" class="input" data-testid="wiz-aspect-select" [ngModel]="aspectRatio()" (ngModelChange)="aspectRatio.set($event)">
                  <option value="9:16">9:16 Vertical</option>
                  <option value="16:9">16:9 Widescreen</option>
                  <option value="2.39:1">2.39:1 CinemaScope</option>
                  <option value="1:1">1:1 Square</option>
                </select>
              </div>
              <div class="field">
                <label for="wiz-steps">Default Steps</label>
                <input id="wiz-steps" type="number" min="1" max="40" class="input" data-testid="wiz-steps-input" [ngModel]="steps()" (ngModelChange)="steps.set(+$event)" />
              </div>
            </div>

            @if (pipeline() !== 'checkpoint-t2i') {
              <div class="two-col">
                <div class="field">
                  <label for="wiz-frames">Frames (24fps)</label>
                  <select id="wiz-frames" class="input" [ngModel]="frames()" (ngModelChange)="frames.set(+$event)">
                    <option [ngValue]="22">22 frames (~0.9s smoke)</option>
                    <option [ngValue]="73">73 frames (~3.0s standard)</option>
                    <option [ngValue]="124">124 frames (~5.1s extended)</option>
                  </select>
                </div>
                <div class="field">
                  <label for="wiz-chunks">Low-VRAM Chunks</label>
                  <input id="wiz-chunks" type="number" min="1" max="16" class="input" [ngModel]="headChunks()" (ngModelChange)="headChunks.set(+$event)" />
                </div>
              </div>
            }

            <div class="two-col">
              <div class="field">
                <label for="wiz-key">Template Key (optional)</label>
                <input id="wiz-key" class="input" data-testid="wiz-key-input" [ngModel]="customKey()" (ngModelChange)="customKey.set($event)" placeholder="auto-generated" />
              </div>
              <div class="field">
                <label for="wiz-name">Display Name (optional)</label>
                <input id="wiz-name" class="input" data-testid="wiz-name-input" [ngModel]="customName()" (ngModelChange)="customName.set($event)" placeholder="auto-generated" />
              </div>
            </div>

            <div class="wiz-actions">
              <button
                type="button"
                class="btn"
                data-testid="wiz-load-workbench-btn"
                (click)="emitDraftToWorkbench()">
                Load into Workbench
              </button>
              <button
                type="button"
                class="btn primary"
                data-testid="wiz-import-activate-btn"
                [disabled]="importing()"
                (click)="importAndActivate(false)">
                {{ importing() ? 'Importing…' : 'Import & Activate' }}
              </button>
              <button
                type="button"
                class="btn primary"
                data-testid="wiz-import-smoke-btn"
                [disabled]="importing()"
                (click)="importAndActivate(true)">
                Import + 4-Step Smoke Test ▶
              </button>
            </div>
          }
        </aside>
      </div>
    }
  `,
  styles: [`
    .wiz-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.72); z-index: 125;
      display: flex; justify-content: flex-end;
    }
    .wiz-drawer {
      width: min(500px, 100vw); height: 100%; border-radius: 0; border-right: 0;
      overflow-y: auto; display: flex; flex-direction: column; gap: 12px; padding: 18px;
    }
    .head-row { display: flex; justify-content: space-between; align-items: flex-start; gap: 8px; }
    h2 { margin: 0; font-size: 16px; }
    .sub-badges { display: flex; gap: 6px; margin-top: 6px; flex-wrap: wrap; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; font-weight: 600; color: var(--muted); } }
    .err-box { padding: 10px; border-radius: 8px; border: 1px solid rgba(239, 68, 68, 0.5); color: #fecaca; font-size: 12.5px; }
    .wiz-actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 6px; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class TemplateDiscoveryWizardComponent {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);

  readonly open = input<boolean>(false);
  readonly closed = output<void>();
  readonly draftGenerated = output<{ workflowJson: string; descriptorJson: string; notes: string }>();
  readonly templateImported = output<{ template: WorkflowTemplate; smokeJobId?: string }>();

  readonly loading = signal(false);
  readonly importing = signal(false);
  readonly error = signal('');
  readonly catalog = signal<ServerCatalogResponse | null>(null);

  readonly pipeline = signal<DiscoveryPipelineKind>('minimax-h3-t2v');
  readonly unetName = signal('minimax_h3_fl2va_pruned_int8_convrot.safetensors');
  readonly clipName = signal('qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors');
  readonly vaeName = signal('minimax_h3_video_vae_int8_convrot.safetensors');
  readonly checkpointName = signal('v1-5-pruned-emaonly.safetensors');
  readonly aspectRatio = signal<'9:16' | '16:9' | '2.39:1' | '1:1'>('9:16');
  readonly steps = signal(8);
  readonly frames = signal(73);
  readonly headChunks = signal(4);
  readonly customKey = signal('');
  readonly customName = signal('');

  readonly currentDraft = computed(() =>
    buildDiscoveredTemplateDraft({
      pipeline: this.pipeline(),
      key: this.customKey(),
      displayName: this.customName(),
      aspectRatio: this.aspectRatio(),
      unetName: this.unetName(),
      clipName: this.clipName(),
      vaeName: this.vaeName(),
      checkpointName: this.checkpointName(),
      steps: this.steps(),
      frames: this.frames(),
      headChunks: this.headChunks(),
    })
  );

  constructor() {
    effect(() => {
      if (this.open()) {
        this.fetchCatalog();
      }
    });
  }

  @HostListener('window:keydown.escape')
  onEsc(): void {
    if (this.open()) this.closed.emit();
  }

  private fetchCatalog(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.getTemplateServerCatalog().subscribe({
      next: cat => {
        this.catalog.set(cat);
        this.pipeline.set(chooseDefaultPipeline(cat));
        if (cat.unets.length > 0) this.unetName.set(cat.unets[0]);
        if (cat.clips.length > 0) this.clipName.set(cat.clips[0]);
        if (cat.vaes.length > 0) {
          const vidVae = cat.vaes.find(v => v.toLowerCase().includes('video')) ?? cat.vaes[0];
          this.vaeName.set(vidVae);
        }
        if (cat.checkpoints.length > 0) this.checkpointName.set(cat.checkpoints[0]);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.error.set(this.fb.extractError(err, 'Failed to read ComfyUI /object_info catalog'));
      },
    });
  }

  emitDraftToWorkbench(): void {
    this.draftGenerated.emit(this.currentDraft());
    this.closed.emit();
  }

  importAndActivate(runSmoke: boolean): void {
    const draft = this.currentDraft();
    this.importing.set(true);
    this.api.importTemplate(draft.workflowJson, draft.descriptorJson, true, draft.notes).subscribe({
      next: created => {
        if (!runSmoke) {
          this.importing.set(false);
          this.fb.ok(`Imported & activated "${created.displayName}"`);
          this.templateImported.emit({ template: created });
          this.closed.emit();
          return;
        }
        this.api.smokeTestTemplate(created.id, { maxSteps: 4 }).subscribe({
          next: smoke => {
            this.importing.set(false);
            this.fb.ok(`Imported "${created.displayName}" and queued 4-step smoke test`);
            this.templateImported.emit({ template: created, smokeJobId: smoke.jobId });
            this.closed.emit();
          },
          error: err => {
            this.importing.set(false);
            this.fb.error(this.fb.extractError(err, 'Imported template, but smoke test failed to queue'));
            this.templateImported.emit({ template: created });
            this.closed.emit();
          },
        });
      },
      error: err => {
        this.importing.set(false);
        this.fb.error(this.fb.extractError(err, 'Failed to import discovered template'));
      },
    });
  }
}
