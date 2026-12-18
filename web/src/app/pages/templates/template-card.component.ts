import { DatePipe, JsonPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnDestroy, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { Asset, DescriptorBinding, OutputClip, TemplateDetail, WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';

interface ServerCheckState {
  loading: boolean;
  compatible?: boolean;
  requiredCount?: number;
  missingClasses?: string[];
  missingInputs?: string[];
  missingModels?: string[];
  isMockTemplate?: boolean;
  serverMode?: string;
  error?: string;
}

interface DryRunWrite {
  address: string;
  oldValue: unknown;
  newValue: unknown;
}

@Component({
  selector: 'app-template-card',
  standalone: true,
  imports: [FormsModule, JsonPipe, DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="tpl-item-wrap">
      <div class="tpl-item">
        <div class="tpl-title-row">
          <strong>{{ template().displayName }}</strong>
          <span class="badge">{{ template().key }} v{{ template().version }}</span>
          <span class="badge">{{ template().kind }}</span>
          @if (isLikelyMockTemplate()) {
            <span class="badge warn" data-testid="tpl-mock-trust-badge">
              {{ isLiveRemoteMode() ? '⚠ Mock Only (Incompatible w/ Live)' : 'Mock Emulator' }}
            </span>
          } @else if (serverCheck()?.compatible) {
            <span class="badge ok" data-testid="tpl-verified-badge">✓ Server Verified</span>
          }
          @if (template().isActive) {
            <span class="badge ok">Active</span>
          } @else {
            <span class="badge warn" data-testid="tpl-inactive-badge">Inactive</span>
          }
        </div>
        <div class="actions">
          <button
            type="button"
            class="btn sm"
            data-testid="tpl-toggle-active-btn"
            (click)="toggleActive.emit(template())">
            {{ template().isActive ? 'Deactivate' : 'Activate' }}
          </button>
          <button
            type="button"
            class="btn sm"
            (click)="onDryRunClick()"
            data-testid="tpl-dryrun-btn">
            Dry-Run Diff
          </button>
          <button
            type="button"
            class="btn sm"
            data-testid="tpl-check-server-btn"
            [disabled]="serverCheck()?.loading"
            (click)="checkServer()">
            {{ serverCheck()?.loading ? 'Checking…' : 'Check Server' }}
          </button>
          <button
            type="button"
            class="btn sm"
            data-testid="tpl-smoke-test-btn"
            [disabled]="smokeRunning()"
            (click)="runSmokeTest()">
            {{ smokeRunning() ? 'Testing…' : '▶ Smoke Test (4-step)' }}
          </button>
          <button type="button" class="btn sm" (click)="toggleInspect()">
            {{ inspectOpen() ? 'Hide Inspect' : 'Inspect' }}
          </button>
          <button type="button" class="btn sm" (click)="emitLoadIntoImporter()">
            Load into Importer
          </button>
          @if (template().isActive) {
            <a
              class="btn sm primary"
              [routerLink]="['/compose']"
              [queryParams]="{ templateId: template().id }"
              data-testid="tpl-use-compose-btn">
              Use in Compose →
            </a>
          }
        </div>
      </div>

      @if (template().notes) {
        <div class="tpl-notes muted">Note: {{ template().notes }}</div>
      }

      @if (serverCheck(); as sc) {
        @if (!sc.loading) {
          <div class="sc-banner" data-testid="tpl-server-check-banner" [class.ok]="sc.compatible" [class.err]="!sc.compatible">
            @if (sc.error) {
              <span>{{ sc.error }}</span>
            } @else if (sc.compatible) {
              <span>Compatible with connected ComfyUI server ({{ sc.requiredCount }} node classes &amp; inputs verified).</span>
            } @else {
              <div class="sc-issues">
                @if (sc.missingClasses?.length) {
                  <div><strong>Missing ComfyUI nodes:</strong> {{ sc.missingClasses!.join(', ') }}</div>
                }
                @if (sc.missingInputs?.length) {
                  <div><strong>Input schema mismatch:</strong> {{ sc.missingInputs!.join(' · ') }}</div>
                }
                @if (sc.missingModels?.length) {
                  <div><strong>Missing models on server:</strong> {{ sc.missingModels!.join(' · ') }}</div>
                }
              </div>
            }
          </div>
        }
      }

      @if (smokeStatusMsg() || smokeClip()) {
        <div class="smoke-box" data-testid="tpl-smoke-panel">
          <div class="panel-head">
            <strong>Live Smoke Test</strong>
            <div class="panel-actions">
              <span class="muted">{{ smokeStatusMsg() }}</span>
              <button type="button" class="btn sm" (click)="clearSmokePreview()">Dismiss</button>
            </div>
          </div>
          @if (smokeClip(); as scClip) {
            <div class="smoke-preview" data-testid="tpl-smoke-preview">
              @if (scClip.mediaType === 'Image') {
                <img [src]="scClip.mediaUrl || scClip.posterUrl" alt="Smoke test still" />
              } @else {
                <video [src]="scClip.videoUrl" [poster]="scClip.posterUrl" controls autoplay muted loop playsinline></video>
              }
              <div class="muted">
                Ingested as <code>Archived</code> (tag: <code>smoke-test</code>) · {{ scClip.width }}×{{ scClip.height }}
              </div>
            </div>
          }
        </div>
      }

      <details class="bindings-details" data-testid="tpl-bindings-summary">
        <summary>Bindings Summary ({{ template().descriptor.bindings.length }})</summary>
        <div class="bindings-list">
          @for (b of template().descriptor.bindings; track b.name) {
            <div class="binding-row">
              <code>{{ b.name }}</code>
              <span class="badge">{{ b.type }}</span>
              @if (b.required) { <span class="badge warn">required</span> }
              @if (b.media?.accepts?.length) { <span class="muted">{{ b.media!.accepts.join('/') }}</span> }
            </div>
          }
        </div>
      </details>

      @if (dryRunOpen()) {
        <div class="panel-box">
          <div class="panel-head">
            <strong>Interactive Dry-Run</strong>
            <div class="panel-actions">
              <button type="button" class="btn sm primary" [disabled]="dryRunLoading()" (click)="executeDryRun()">
                {{ dryRunLoading() ? 'Running…' : 'Run Dry-Run' }}
              </button>
              <button type="button" class="btn sm" (click)="dryRunOpen.set(false)">Close</button>
            </div>
          </div>

          <div class="dry-inputs">
            @for (b of template().descriptor.bindings; track b.name) {
              <div class="dry-field">
                <label>
                  {{ b.label || b.name }}
                  <span class="muted">({{ b.type }}@if (b.required) {, required})</span>
                </label>
                @if (b.type === 'media') {
                  <select
                    class="input sm-in"
                    [ngModel]="dryAssets()[b.name] || ''"
                    (ngModelChange)="setDryAsset(b.name, $event)">
                    <option value="">— Select library asset —</option>
                    @for (a of assetsForBinding(b); track a.id) {
                      <option [value]="a.id">{{ a.originalFileName }} ({{ a.mediaType }})</option>
                    }
                  </select>
                } @else if (b.type === 'bool') {
                  <input
                    type="checkbox"
                    [ngModel]="!!dryParams()[b.name]"
                    (ngModelChange)="setDryParam(b.name, $event)" />
                } @else if (b.type === 'enum' && b.constraints?.values?.length) {
                  <select
                    class="input sm-in"
                    [ngModel]="dryParams()[b.name]"
                    (ngModelChange)="setDryParam(b.name, $event)">
                    @for (v of b.constraints!.values!; track $index) {
                      <option [ngValue]="v">{{ v }}</option>
                    }
                  </select>
                } @else {
                  <input
                    class="input sm-in"
                    [type]="b.type === 'int' || b.type === 'float' || b.type === 'seed' ? 'number' : 'text'"
                    [ngModel]="dryParams()[b.name] ?? ''"
                    (ngModelChange)="setDryParam(b.name, parseParamValue(b, $event))" />
                }
              </div>
            }
          </div>

          @if (dryRunError()) {
            <div class="sc-banner err">{{ dryRunError() }}</div>
          }

          @if (dryRunWrites(); as writes) {
            <div class="dry-run" data-testid="tpl-dryrun-result">
              <h4>Dry-Run Writes ({{ writes.length }})</h4>
              @if (writes.length === 0) {
                <p class="muted">No node input writes produced.</p>
              } @else {
                <div class="diff-table-wrap">
                  <table class="diff-table">
                    <thead>
                      <tr>
                        <th>Target</th>
                        <th>Original</th>
                        <th>Bound</th>
                      </tr>
                    </thead>
                    <tbody>
                      @for (w of writes; track w.address) {
                        <tr>
                          <td class="mono">{{ w.address }}</td>
                          <td class="mono muted">{{ formatVal(w.oldValue) }}</td>
                          <td class="mono bound-val">{{ formatVal(w.newValue) }}</td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
              }
            </div>
          }
        </div>
      }

      @if (inspectOpen()) {
        <div class="panel-box">
          <div class="panel-head">
            <strong>Template Details &amp; Swagger Parameters</strong>
            <button type="button" class="btn sm" (click)="inspectOpen.set(false)">Close</button>
          </div>

          <!-- Swagger-Style Parameter Table -->
          <div class="diff-table-wrap">
            <table class="diff-table">
              <thead>
                <tr>
                  <th>Name</th>
                  <th>Type &amp; Constraints</th>
                  <th>Default</th>
                  <th>Target Ref</th>
                </tr>
              </thead>
              <tbody>
                @for (b of template().descriptor.bindings; track b.name) {
                  <tr>
                    <td>
                      <code class="mono">{{ b.name }}</code>
                      @if (b.required) { <span class="req-star">*</span> }
                    </td>
                    <td class="mono">
                      <span class="badge">{{ b.type }}</span>
                      @if (formatConstraints(b)) {
                        <span class="muted"> {{ formatConstraints(b) }}</span>
                      }
                    </td>
                    <td class="mono muted">{{ b.default !== undefined ? formatVal(b.default) : '—' }}</td>
                    <td class="mono muted">{{ formatTargets(b) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>

          <!-- Example Payload | Schema Toggle -->
          <div class="sw-payload-box">
            <div class="panel-head">
              <div class="sw-tabs">
                <button
                  type="button"
                  class="sw-tab"
                  [class.active]="payloadTab() === 'example'"
                  (click)="payloadTab.set('example')">
                  Example Payload
                </button>
                <button
                  type="button"
                  class="sw-tab"
                  [class.active]="payloadTab() === 'schema'"
                  (click)="payloadTab.set('schema')">
                  Schema
                </button>
              </div>
              <button type="button" class="btn sm" (click)="copyExamplePayload()">Copy Example Payload</button>
            </div>
            @if (payloadTab() === 'example') {
              <pre class="mono detail-pre">{{ examplePayload() | json }}</pre>
            } @else {
              <pre class="mono detail-pre">{{ payloadSchema() | json }}</pre>
            }
          </div>

          @if (detailLoading()) {
            <p class="muted">Loading template details…</p>
          } @else if (detail(); as d) {
            <div class="detail-meta">
              <div><span class="muted">Created:</span> {{ d.createdAt | date:'medium' }}</div>
              <div><span class="muted">Workflow SHA-256:</span> <code class="mono">{{ d.workflowSha256 }}</code></div>
              @if (d.notes) {
                <div><span class="muted">Notes:</span> {{ d.notes }}</div>
              }
            </div>
            <details>
              <summary class="muted">Descriptor JSON</summary>
              <pre class="mono detail-pre">{{ d.descriptor | json }}</pre>
            </details>
            <details>
              <summary class="muted">Workflow API JSON</summary>
              <pre class="mono detail-pre">{{ d.workflow | json }}</pre>
            </details>
          }
        </div>
      }
    </div>
  `,
  styles: [`
    .tpl-item-wrap {
      display: flex; flex-direction: column; gap: 8px; padding: 10px;
      background: var(--bg); border-radius: 8px; border: 1px solid var(--border);
    }
    .tpl-item { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .tpl-title-row { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .actions { display: flex; gap: 6px; flex-wrap: wrap; }
    .muted { color: var(--muted); font-size: 12px; }
    .tpl-notes { font-size: 12px; }
    .sc-banner {
      padding: 7px 10px; border-radius: 6px; font-size: 12px;
      border: 1px solid var(--border); background: var(--surface);
    }
    .sc-banner.ok { border-color: rgba(34, 197, 94, 0.45); color: #86efac; }
    .sc-issues { display: flex; flex-direction: column; gap: 4px; }
    .smoke-box {
      border: 1px solid rgba(34, 211, 238, 0.4); border-radius: 8px; padding: 10px;
      background: rgba(34, 211, 238, 0.06); display: flex; flex-direction: column; gap: 8px;
    }
    .smoke-preview {
      display: flex; flex-direction: column; gap: 6px;
      img, video { max-height: 220px; max-width: 100%; object-fit: contain; border-radius: 6px; background: #000; }
    }
    .sc-banner.err { border-color: rgba(239, 68, 68, 0.45); color: #fca5a5; }
    .bindings-details { font-size: 12px; summary { cursor: pointer; color: var(--muted); } }
    .bindings-list { display: flex; flex-wrap: wrap; gap: 6px; padding-top: 6px; }
    .binding-row {
      display: inline-flex; align-items: center; gap: 4px; padding: 3px 6px;
      border-radius: 6px; background: var(--surface); border: 1px solid var(--border);
    }
    .panel-box {
      background: var(--surface); border: 1px solid var(--border); border-radius: 8px;
      padding: 10px; display: flex; flex-direction: column; gap: 8px;
    }
    .panel-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
    .panel-actions { display: flex; gap: 6px; }
    .dry-inputs { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: 8px; }
    .dry-field { display: flex; flex-direction: column; gap: 4px; }
    .dry-field label { font-size: 11px; font-weight: 600; color: var(--text); }
    .sm-in { padding: 5px 8px; font-size: 12px; }
    .dry-run h4 { margin: 0 0 6px; font-size: 12px; color: var(--muted); }
    .diff-table-wrap { max-height: 240px; overflow: auto; border: 1px solid var(--border); border-radius: 6px; }
    .diff-table { width: 100%; border-collapse: collapse; font-size: 12px; }
    .diff-table th, .diff-table td { padding: 6px 8px; border-bottom: 1px solid var(--border); text-align: left; }
    .diff-table th { background: var(--surface-2); color: var(--muted); font-weight: 600; }
    .bound-val { color: #86efac; }
    .mono { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 11.5px; }
    .detail-meta { display: flex; flex-direction: column; gap: 4px; font-size: 12px; word-break: break-all; }
    .detail-pre {
      background: var(--bg); padding: 8px; border-radius: 6px; border: 1px solid var(--border);
      max-height: 220px; overflow: auto; margin: 6px 0 0;
    }
    .req-star { color: #f87171; font-weight: 700; margin-left: 2px; }
    .sw-payload-box { display: flex; flex-direction: column; gap: 6px; }
    .sw-tabs { display: flex; gap: 4px; }
    .sw-tab {
      padding: 3px 9px; border-radius: 6px; border: 1px solid var(--border);
      background: var(--bg); color: var(--muted); font-size: 11.5px; font-weight: 600;
    }
    .sw-tab.active { background: var(--surface-2); color: var(--text); border-color: var(--cyan); }
  `],
})
export class TemplateCardComponent implements OnDestroy {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly subs: Subscription[] = [];

  readonly template = input.required<WorkflowTemplate>();
  readonly initialSmokeJobId = input<string | null>(null);
  readonly toggleActive = output<WorkflowTemplate>();
  readonly loadIntoImporter = output<TemplateDetail>();

  readonly serverCheck = signal<ServerCheckState | null>(null);
  readonly smokeRunning = signal(false);
  readonly smokeJobId = signal<string | null>(null);
  readonly smokeStatusMsg = signal('');
  readonly smokeClip = signal<OutputClip | null>(null);

  readonly isLikelyMockTemplate = computed(() => {
    const sc = this.serverCheck();
    if (sc?.isMockTemplate !== undefined) return sc.isMockTemplate;
    const t = this.template();
    return t.key.toLowerCase().startsWith('mock-') || t.displayName.toLowerCase().startsWith('mock ');
  });

  readonly isLiveRemoteMode = computed(() => this.rt.serverStatus().mode === 'RemoteLan');

  constructor() {
    effect(() => {
      const initJobId = this.initialSmokeJobId();
      if (initJobId && this.smokeJobId() !== initJobId) {
        this.trackSmokeJob(initJobId);
      }
    });

    this.subs.push(
      this.rt.clipReady$.subscribe(ev => {
        if (this.smokeJobId() && ev.jobId === this.smokeJobId()) {
          this.smokeRunning.set(false);
          this.smokeStatusMsg.set('Smoke test succeeded ✓');
          this.api.getClipDetail(ev.clipId).subscribe({
            next: res => this.smokeClip.set(res.clip),
            error: () => { /* ignore */ },
          });
        }
      }),
      this.rt.queueDirty$.subscribe(() => {
        const jid = this.smokeJobId();
        if (jid && this.smokeRunning()) {
          this.reconcileSmokeJob(jid);
        }
      })
    );
  }

  ngOnDestroy(): void {
    for (const s of this.subs) s.unsubscribe();
  }

  readonly dryRunOpen = signal(false);
  readonly dryRunLoading = signal(false);
  readonly dryRunError = signal('');
  readonly dryRunWrites = signal<DryRunWrite[] | null>(null);
  readonly dryParams = signal<Record<string, unknown>>({});
  readonly dryAssets = signal<Record<string, string>>({});
  readonly libraryAssets = signal<Asset[]>([]);
  private assetsLoaded = false;

  readonly inspectOpen = signal(false);
  readonly payloadTab = signal<'example' | 'schema'>('example');
  readonly detailLoading = signal(false);
  readonly detail = signal<TemplateDetail | null>(null);

  checkServer(): void {
    this.serverCheck.set({ loading: true });
    this.api.checkTemplateServer(this.template().id).subscribe({
      next: res => {
        this.serverCheck.set({
          loading: false,
          compatible: res.compatible,
          requiredCount: res.requiredClasses?.length ?? 0,
          missingClasses: res.missingClasses,
          missingInputs: res.missingInputs ?? [],
          missingModels: res.missingModels ?? [],
          isMockTemplate: res.isMockTemplate,
          serverMode: res.serverMode,
        });
      },
      error: err => {
        this.serverCheck.set({
          loading: false,
          compatible: false,
          error: this.fb.extractError(err, 'Failed to check connected ComfyUI server'),
        });
      },
    });
  }

  runSmokeTest(): void {
    this.smokeRunning.set(true);
    this.smokeClip.set(null);
    this.smokeStatusMsg.set('Queuing 4-step smoke test…');
    this.api.smokeTestTemplate(this.template().id, { maxSteps: 4 }).subscribe({
      next: res => {
        this.trackSmokeJob(res.jobId);
        this.fb.ok(`Queued smoke test for "${this.template().displayName}"`);
      },
      error: err => {
        this.smokeRunning.set(false);
        const msg = this.fb.extractError(err, 'Failed to start smoke test');
        this.smokeStatusMsg.set(msg);
        this.fb.error(msg);
      },
    });
  }

  private trackSmokeJob(jobId: string): void {
    this.smokeJobId.set(jobId);
    this.smokeRunning.set(true);
    this.smokeStatusMsg.set('Running on GPU queue…');
    this.reconcileSmokeJob(jobId);
  }

  private reconcileSmokeJob(jobId: string): void {
    this.api.getClips({ status: 'Archived', tag: 'smoke-test', limit: 20 }).subscribe({
      next: res => {
        const found = res.items.find(c => c.jobId === jobId);
        if (found) {
          this.smokeRunning.set(false);
          this.smokeStatusMsg.set('Smoke test succeeded ✓');
          this.smokeClip.set(found);
          return;
        }
        this.api.getQueue().subscribe({
          next: q => {
            const match = q.items.find(x => x.id === jobId);
            if (match?.state === 'Failed') {
              this.smokeRunning.set(false);
              this.smokeStatusMsg.set(`Smoke test failed: ${match.lastError || match.failureKind || 'Error'}`);
            }
          },
          error: () => { /* ignore */ },
        });
      },
      error: () => { /* ignore */ },
    });
  }

  clearSmokePreview(): void {
    this.smokeJobId.set(null);
    this.smokeClip.set(null);
    this.smokeStatusMsg.set('');
  }

  onDryRunClick(): void {
    if (!this.dryRunOpen()) {
      this.initDryRunDefaults();
      this.dryRunOpen.set(true);
    }

    const hasMedia = this.template().descriptor.bindings.some(b => b.type === 'media');
    if (hasMedia && !this.assetsLoaded) {
      this.assetsLoaded = true;
      this.api.getAssets().subscribe({
        next: res => this.libraryAssets.set(res.items),
        error: () => { /* ignore asset load errors */ },
      });
    }

    const missingRequiredMedia = this.template().descriptor.bindings.some(
      b => b.type === 'media' && b.required && !this.dryAssets()[b.name]
    );
    if (missingRequiredMedia) {
      this.dryRunError.set('Select required media asset(s) below and click Run Dry-Run.');
      return;
    }

    this.executeDryRun();
  }

  executeDryRun(): void {
    this.dryRunLoading.set(true);
    this.dryRunError.set('');
    const assetsPayload: Record<string, string[]> = {};
    for (const [role, assetId] of Object.entries(this.dryAssets())) {
      if (assetId) assetsPayload[role] = [assetId];
    }

    this.api.dryRunTemplate(this.template().id, this.dryParams(), assetsPayload).subscribe({
      next: res => {
        this.dryRunWrites.set(res.writes);
        this.dryRunLoading.set(false);
      },
      error: err => {
        this.dryRunError.set(this.fb.extractError(err, 'Dry-run failed'));
        this.dryRunLoading.set(false);
      },
    });
  }

  private initDryRunDefaults(): void {
    const params: Record<string, unknown> = {};
    for (const b of this.template().descriptor.bindings) {
      if (b.type === 'media') continue;
      if (b.default !== undefined && b.default !== null) {
        params[b.name] = b.default;
      } else if (b.type === 'seed') {
        params[b.name] = 42;
      } else if (b.type === 'int' || b.type === 'float') {
        params[b.name] = b.constraints?.min ?? 1;
      } else if (b.type === 'bool') {
        params[b.name] = false;
      } else if (b.type === 'enum' && b.constraints?.values?.length) {
        params[b.name] = b.constraints.values[0];
      } else if (b.required || b.name === 'prompt') {
        params[b.name] = 'dry-run test prompt';
      }
    }
    this.dryParams.set(params);
    this.dryRunWrites.set(null);
    this.dryRunError.set('');
  }

  setDryParam(name: string, value: unknown): void {
    this.dryParams.update(p => ({ ...p, [name]: value }));
  }

  setDryAsset(name: string, assetId: string): void {
    this.dryAssets.update(a => ({ ...a, [name]: assetId }));
  }

  parseParamValue(b: DescriptorBinding, raw: unknown): unknown {
    if (b.type === 'int' || b.type === 'seed') {
      const n = Number(raw);
      return Number.isNaN(n) ? raw : Math.trunc(n);
    }
    if (b.type === 'float') {
      const n = Number(raw);
      return Number.isNaN(n) ? raw : n;
    }
    return raw;
  }

  assetsForBinding(b: DescriptorBinding): Asset[] {
    const accepts = b.media?.accepts;
    if (!accepts?.length) return this.libraryAssets();
    return this.libraryAssets().filter(a => accepts.includes(a.mediaType));
  }

  formatVal(val: unknown): string {
    if (val === undefined) return '—';
    if (typeof val === 'string') return val;
    return JSON.stringify(val);
  }

  formatConstraints(b: DescriptorBinding): string {
    const parts: string[] = [];
    if (b.constraints?.min !== undefined) parts.push(`min:${b.constraints.min}`);
    if (b.constraints?.max !== undefined) parts.push(`max:${b.constraints.max}`);
    if (b.constraints?.step !== undefined) parts.push(`step:${b.constraints.step}`);
    if (b.constraints?.maxLength !== undefined) parts.push(`maxLen:${b.constraints.maxLength}`);
    if (b.constraints?.values?.length) parts.push(`[${b.constraints.values.join(' | ')}]`);
    if (b.media?.accepts?.length) parts.push(`accepts:${b.media.accepts.join('/')}`);
    return parts.join(', ');
  }

  formatTargets(b: DescriptorBinding): string {
    const refs = (b.targets ?? []).map(t => t.ref ?? t.jsonPath).filter(Boolean);
    return refs.length ? refs.join(', ') : '—';
  }

  examplePayload(): { parameters: Record<string, unknown>; assets?: Record<string, string[]> } {
    const parameters: Record<string, unknown> = {};
    const assets: Record<string, string[]> = {};
    for (const b of this.template().descriptor.bindings) {
      if (b.type === 'media') {
        assets[b.name] = ['<asset-guid>'];
      } else if (b.default !== undefined && b.default !== null) {
        parameters[b.name] = b.default;
      } else if (b.type === 'seed') {
        parameters[b.name] = 42;
      } else if (b.type === 'int' || b.type === 'float') {
        parameters[b.name] = b.constraints?.min ?? 1;
      } else if (b.type === 'bool') {
        parameters[b.name] = false;
      } else if (b.type === 'enum' && b.constraints?.values?.length) {
        parameters[b.name] = b.constraints.values[0];
      } else {
        parameters[b.name] = `<${b.name}>`;
      }
    }
    return Object.keys(assets).length ? { parameters, assets } : { parameters };
  }

  payloadSchema(): Record<string, unknown> {
    const paramProps: Record<string, unknown> = {};
    const requiredParams: string[] = [];
    const assetProps: Record<string, unknown> = {};
    for (const b of this.template().descriptor.bindings) {
      if (b.type === 'media') {
        assetProps[b.name] = {
          type: 'array',
          items: 'uuid',
          accepts: b.media?.accepts ?? ['Image'],
          required: !!b.required,
        };
      } else {
        paramProps[b.name] = {
          type: b.type,
          required: !!b.required,
          ...(b.default !== undefined ? { default: b.default } : {}),
          ...(b.constraints ? { constraints: b.constraints } : {}),
        };
        if (b.required) requiredParams.push(b.name);
      }
    }
    return {
      parameters: { type: 'object', required: requiredParams, properties: paramProps },
      ...(Object.keys(assetProps).length ? { assets: { type: 'object', properties: assetProps } } : {}),
    };
  }

  async copyExamplePayload(): Promise<void> {
    try {
      await navigator.clipboard.writeText(JSON.stringify(this.examplePayload(), null, 2));
      this.fb.ok('Copied example payload');
    } catch {
      this.fb.error('Clipboard write unavailable');
    }
  }

  toggleInspect(): void {
    const next = !this.inspectOpen();
    this.inspectOpen.set(next);
    if (next && !this.detail()) {
      this.fetchDetail();
    }
  }

  emitLoadIntoImporter(): void {
    const cached = this.detail();
    if (cached) {
      this.loadIntoImporter.emit(cached);
      return;
    }
    this.api.getTemplateDetail(this.template().id).subscribe({
      next: d => {
        this.detail.set(d);
        this.loadIntoImporter.emit(d);
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to load template details')),
    });
  }

  private fetchDetail(): void {
    this.detailLoading.set(true);
    this.api.getTemplateDetail(this.template().id).subscribe({
      next: d => {
        this.detail.set(d);
        this.detailLoading.set(false);
      },
      error: err => {
        this.detailLoading.set(false);
        this.fb.error(this.fb.extractError(err, 'Failed to load template details'));
      },
    });
  }
}
