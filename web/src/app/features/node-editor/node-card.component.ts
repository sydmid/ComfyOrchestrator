import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { FFlowModule } from '@foblex/flow';
import {
  Asset,
  OutputClip,
  PipelineDiagnosticDto,
  PipelineEdgeDto,
  PipelineNodeDto,
  PipelineNodeRunDto,
  WorkflowTemplate,
} from '../../core/models';
import {
  NodePortSpec,
  PIPELINE_NODE_TYPES,
  connectorCategoryForPort,
  detectTemplateDrift,
  getPortVisualStyle,
  getStaticNodeDefinition,
  makeInputConnectorId,
  makeOutputConnectorId,
  resolveNodePorts,
} from './node-type-registry';

@Component({
  selector: 'app-node-card',
  standalone: true,
  imports: [FFlowModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div
      class="node-card"
      [class.selected]="selected()"
      [class.bypassed]="node().bypass"
      [class.has-error]="errorCount() > 0"
      [class.has-drift]="hasDrift()"
      [attr.data-testid]="'node-card-' + node().id"
      (click)="selectNode.emit(node().id)">
      <div class="node-header" fDragHandle>
        <span class="kind-pill">{{ shortTag() }}</span>
        <span class="node-title" [title]="node().label">{{ node().label }}</span>
        <div class="header-icons">
          @if (node().bypass) {
            <span class="mini-badge mute" title="Bypassed">M</span>
          }
          @if (hasDrift()) {
            <span class="mini-badge warn" title="Template update or port mismatch">!</span>
          }
          @if (errorCount() > 0) {
            <span class="mini-badge err" [title]="errorSummary()">{{ errorCount() }}</span>
          }
          <span class="status-dot" [class.err]="errorCount() > 0 || runStatus() === 'Failed'" [class.warn]="hasDrift()" [class.ok]="runStatus() === 'Succeeded'" [class.cached]="runStatus() === 'Cached'" [class.run]="runStatus() === 'Running' || runStatus() === 'Queued'"></span>
        </div>
      </div>

      @if (nodeRun(); as nr) {
        <div class="run-strip">
          <span class="status-pill" [attr.data-status]="nr.status" [attr.data-testid]="'node-status-' + node().id">
            {{ nr.status }}@if (nr.status === 'Running') { · {{ roundedPct() }}% }
          </span>
          @if (nr.status === 'Cached') {
            <span class="cache-pill" [attr.data-testid]="'node-cache-badge-' + node().id">⚡ Cached</span>
          }
          @if (hasOutput() && (nr.status === 'Succeeded' || nr.status === 'Cached')) {
            <button
              type="button"
              class="mini-act"
              [attr.data-testid]="'node-inspect-btn-' + node().id"
              (click)="$event.stopPropagation(); inspectNode.emit(nr)">
              Inspect
            </button>
          }
        </div>
        @if (nr.status === 'Running') {
          <div class="prog-bar"><div class="prog-fill" [style.width.%]="roundedPct()"></div></div>
        }
        @if (nr.status === 'Failed') {
          <div class="err-strip">
            <span class="err-msg" [title]="nr.errorMessage || 'Failed'">{{ nr.errorMessage || 'Execution failed' }}</span>
            <button
              type="button"
              class="mini-act warn"
              [attr.data-testid]="'node-resume-btn-' + node().id"
              (click)="$event.stopPropagation(); resumeFrom.emit(node().id)">
              Resume
            </button>
          </div>
        }
      }

      <div class="node-summary">
        @if (previewThumbUrl(); as url) {
          <div class="thumb-frame">
            <img
              class="thumb"
              [src]="url"
              [alt]="node().label"
              loading="lazy"
              [attr.data-testid]="'node-preview-img-' + node().id" />
          </div>
        }
        <div class="summary-text">{{ summaryLine() }}</div>
      </div>

      <div class="ports-grid">
        <div class="ports-col inputs">
          @for (port of resolved().inputs; track port.name) {
            <div class="port-row in">
              <button
                type="button"
                class="socket"
                [attr.data-shape]="visual(port).shape"
                [style.--sock-color]="visual(port).color"
                [attr.data-testid]="'port-in-' + node().id + '-' + port.name"
                [attr.aria-label]="portTitle(port, 'in')"
                [title]="portTitle(port, 'in')"
                fConnector
                fConnectorType="target"
                [fConnectorId]="inId(port.name)"
                [fConnectorCategory]="category(port)"
                [fConnectorMultiple]="port.isMulti"
                fConnectorConnectableSide="left"
                (click)="onInputPortClick($event, port.name)">
              </button>
              <span class="port-label" [class.required]="port.required">{{ port.label }}</span>
            </div>
          }
        </div>

        <div class="ports-col outputs">
          @for (port of resolved().outputs; track port.name) {
            <div class="port-row out">
              <span class="port-label">{{ port.label }}</span>
              <button
                type="button"
                class="socket"
                [class.connecting]="isPendingSource(port.name)"
                [attr.data-shape]="visual(port).shape"
                [style.--sock-color]="visual(port).color"
                [attr.data-testid]="'port-out-' + node().id + '-' + port.name"
                [attr.aria-label]="portTitle(port, 'out')"
                [title]="portTitle(port, 'out')"
                fConnector
                fConnectorType="source"
                [fConnectorId]="outId(port.name)"
                [fConnectorCategory]="category(port)"
                [fCanBeConnectedTo]="connectableCategoriesFor(port)"
                fConnectorConnectableSide="right"
                (click)="onOutputPortClick($event, port.name)">
              </button>
            </div>
          }
        </div>
      </div>
    </div>
  `,
  styles: [`
    .node-card{width:244px;background:var(--surface);border:1px solid var(--border);border-radius:10px;box-shadow:0 8px 20px rgba(0,0,0,.35);user-select:none}
    .node-card.selected{border-color:var(--accent);box-shadow:0 0 0 1px var(--accent)}
    .node-card.bypassed{opacity:.62;border-style:dashed}
    .node-card.has-error{border-color:var(--err)}
    .node-card.has-drift:not(.has-error){border-color:var(--warn)}
    .node-header{display:flex;align-items:center;gap:6px;padding:7px 10px;cursor:grab;background:var(--surface-2);border-bottom:1px solid var(--border);border-radius:9px 9px 0 0}
    .kind-pill{font-size:9px;font-weight:800;padding:1px 5px;border-radius:4px;background:rgba(124,92,255,.22);color:#d8ccff;flex-shrink:0}
    .node-title{font-size:12px;font-weight:600;flex:1;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
    .header-icons,.run-strip,.err-strip{display:flex;align-items:center;gap:4px}
    .mini-badge,.status-pill,.cache-pill,.mini-act{font-size:9.5px;font-weight:700;padding:0 5px;border-radius:999px;line-height:15px}
    .mini-badge.mute{background:#334155;color:#e2e8f0}
    .mini-badge.warn,.status-pill[data-status='Blocked']{background:rgba(245,158,11,.2);color:#fcd34d}
    .mini-badge.err,.status-pill[data-status='Failed']{background:rgba(239,68,68,.24);color:#fca5a5}
    .status-dot{width:7px;height:7px;border-radius:50%;background:var(--muted)}
    .status-dot.warn{background:var(--warn)}.status-dot.err{background:var(--err)}.status-dot.ok{background:var(--ok)}.status-dot.cached{background:var(--cyan)}.status-dot.run{background:var(--accent)}
    .run-strip{padding:4px 10px 2px;flex-wrap:wrap}
    .status-pill{border:1px solid var(--border);color:var(--muted)}
    .status-pill[data-status='Succeeded']{border-color:var(--ok);color:#86efac}
    .status-pill[data-status='Cached'],.cache-pill{border-color:var(--cyan);color:var(--cyan)}
    .status-pill[data-status='Running'],.status-pill[data-status='Queued']{border-color:var(--accent);color:#c4b5fd}
    .mini-act{margin-left:auto;border:1px solid var(--border);background:var(--surface-2);color:var(--text)}
    .mini-act.warn{border-color:var(--warn);color:#fcd34d}
    .prog-bar{height:3px;margin:2px 10px;background:var(--bg);overflow:hidden}
    .prog-fill{height:100%;background:var(--cyan)}
    .err-strip{padding:2px 10px 4px}
    .err-msg{font-size:10px;color:#fca5a5;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;flex:1}
    .node-summary{display:flex;align-items:center;gap:8px;padding:6px 10px;border-bottom:1px solid var(--border);min-height:28px}
    .thumb-frame{width:42px;height:32px;background:#05070a;border-radius:4px;overflow:hidden;flex-shrink:0}
    .thumb{width:100%;height:100%;object-fit:contain;display:block}
    .summary-text{font-size:11px;color:var(--muted);overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
    .ports-grid{display:flex;justify-content:space-between;gap:8px;padding:6px 0}
    .ports-col{display:flex;flex-direction:column;gap:5px;min-width:0;flex:1}
    .port-row{display:flex;align-items:center;gap:6px;min-height:18px}
    .port-row.out{justify-content:flex-end}
    .port-label{font-size:10.5px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
    .port-label.required::after{content:' *';color:var(--warn)}
    .socket{width:12px;height:12px;padding:0;border:2px solid var(--bg);background:var(--sock-color,var(--cyan));cursor:crosshair;flex-shrink:0;border-radius:50%}
    .port-row.in .socket{margin-left:-6px}.port-row.out .socket{margin-right:-6px}
    .socket[data-shape='square'],.socket[data-shape='hexagon'],.socket[data-shape='triangle']{border-radius:2px}
    .socket[data-shape='diamond']{border-radius:2px;transform:rotate(45deg) scale(.86)}
    .socket.connecting,.socket.f-connector-connectable{box-shadow:0 0 0 2px var(--sock-color)}
    .socket.f-connector-not-connectable,.socket.f-node-input-not-connectable,.socket.f-node-output-not-connectable{opacity:.22}
  `],
})
export class NodeCardComponent {
  readonly node = input.required<PipelineNodeDto>();
  readonly selected = input(false);
  readonly templates = input<WorkflowTemplate[]>([]);
  readonly assets = input<Asset[]>([]);
  readonly clips = input<OutputClip[]>([]);
  readonly edges = input<PipelineEdgeDto[]>([]);
  readonly allTargetPorts = input<NodePortSpec[]>([]);
  readonly diagnostics = input<PipelineDiagnosticDto[]>([]);
  readonly nodeRun = input<PipelineNodeRunDto | null>(null);
  readonly pendingConnectFrom = input<{ nodeId: string; portName: string } | null>(null);

  readonly selectNode = output<string>();
  readonly startConnect = output<{ nodeId: string; portName: string }>();
  readonly completeConnect = output<{ nodeId: string; portName: string }>();
  readonly inspectNode = output<PipelineNodeRunDto>();
  readonly resumeFrom = output<string>();

  readonly resolved = computed(() =>
    resolveNodePorts(this.node(), this.templates(), this.assets(), this.clips()),
  );

  readonly shortTag = computed(() => {
    const n = this.node();
    if (n.type === PIPELINE_NODE_TYPES.TemplateRun) return 'TPL';
    return getStaticNodeDefinition(n.type)?.shortTag ?? 'NODE';
  });

  readonly drift = computed(() =>
    detectTemplateDrift(this.node(), this.templates(), this.edges()),
  );

  readonly hasDrift = computed(() => {
    const d = this.drift();
    if (!d) return false;
    return d.templateMissing || d.hasNewerActive || d.shaChanged || d.missingInputPorts.length > 0 || d.missingOutputPorts.length > 0;
  });

  readonly errorCount = computed(() => this.diagnostics().filter(d => d.severity === 'error').length);
  readonly errorSummary = computed(() =>
    this.diagnostics()
      .filter(d => d.severity === 'error')
      .map(d => d.message)
      .join(' | '),
  );

  readonly runStatus = computed(() => this.nodeRun()?.status ?? null);
  readonly roundedPct = computed(() => Math.max(0, Math.min(100, Math.round(this.nodeRun()?.progressPct ?? 0))));
  readonly hasOutput = computed(() => Boolean(this.nodeRun()?.outputAssetId || this.nodeRun()?.outputClipId));

  readonly previewThumbUrl = computed(() => {
    const nr = this.nodeRun();
    if (nr?.previewUrl) return nr.previewUrl;
    if (nr?.outputClipId) return `/api/clips/${nr.outputClipId}/poster`;
    if (nr?.outputAssetId) return `/api/assets/${nr.outputAssetId}/thumb`;
    const n = this.node();
    if (n.type === PIPELINE_NODE_TYPES.SourceAsset && typeof n.params['assetId'] === 'string' && n.params['assetId']) {
      return `/api/assets/${n.params['assetId']}/thumb`;
    }
    if (n.type === PIPELINE_NODE_TYPES.SourceClip && typeof n.params['clipId'] === 'string' && n.params['clipId']) {
      return `/api/clips/${n.params['clipId']}/poster`;
    }
    return null;
  });

  readonly summaryLine = computed(() => {
    const n = this.node();
    if (n.type === PIPELINE_NODE_TYPES.TemplateRun) {
      const tpl = this.templates().find(t => n.templateId && t.id === n.templateId);
      if (tpl) return `${tpl.key} · v${tpl.version}`;
      return n.templateKey ? `${n.templateKey} (missing)` : 'No template bound';
    }
    if (n.type === PIPELINE_NODE_TYPES.SourceAsset) {
      const id = typeof n.params['assetId'] === 'string' ? n.params['assetId'] : '';
      const a = this.assets().find(x => x.id === id);
      return a ? `${a.originalFileName} · ${a.mediaType}` : 'Select Library asset…';
    }
    if (n.type === PIPELINE_NODE_TYPES.SourceClip) {
      const id = typeof n.params['clipId'] === 'string' ? n.params['clipId'] : '';
      const c = this.clips().find(x => x.id === id);
      return c ? `${c.templateKey} · ${c.mediaType ?? 'Video'}` : 'Select Output clip…';
    }
    if (n.type === PIPELINE_NODE_TYPES.SourcePrompt) {
      const txt = typeof n.params['text'] === 'string' ? n.params['text'].trim() : '';
      return txt ? (txt.length > 34 ? `${txt.slice(0, 34)}…` : txt) : 'Empty prompt';
    }
    if (n.type === PIPELINE_NODE_TYPES.MediaFrameCapture) {
      return `Capture @ ${n.params['at_ms'] ?? 0}ms`;
    }
    if (n.type === PIPELINE_NODE_TYPES.MediaTrim) {
      return `Trim ${n.params['start_ms'] ?? 0}–${n.params['end_ms'] ?? 3000}ms`;
    }
    return getStaticNodeDefinition(n.type)?.description ?? n.type;
  });

  inId(port: string): string {
    return makeInputConnectorId(this.node().id, port);
  }

  outId(port: string): string {
    return makeOutputConnectorId(this.node().id, port);
  }

  category(port: NodePortSpec): string {
    return connectorCategoryForPort(port);
  }

  connectableCategoriesFor(port: NodePortSpec): string[] {
    const targets = this.allTargetPorts();
    const out = new Set<string>();
    for (const t of targets) {
      if (this.isCompat(port, t)) out.add(connectorCategoryForPort(t));
    }
    return Array.from(out);
  }

  private isCompat(s: NodePortSpec, t: NodePortSpec): boolean {
    if (s.type === t.type) {
      if (s.type === 'Media' && s.accepts?.length && t.accepts?.length) {
        return s.accepts.some(a => t.accepts!.includes(a));
      }
      return true;
    }
    if (s.type === 'Int' && t.type === 'Float') return true;
    if (s.type === 'Seed' && t.type === 'Int') return true;
    if ((s.type === 'Text' && t.type === 'String') || (s.type === 'String' && t.type === 'Text')) return true;
    if (s.type === 'Enum' && t.type === 'String') return true;
    if (t.type === 'Media' && (s.type === 'Image' || s.type === 'Video' || s.type === 'Audio')) {
      return !t.accepts?.length || t.accepts.includes(s.type);
    }
    if (s.type === 'Media' && (t.type === 'Image' || t.type === 'Video' || t.type === 'Audio')) {
      return !s.accepts?.length || s.accepts.includes(t.type);
    }
    return false;
  }

  visual(port: NodePortSpec) {
    return getPortVisualStyle(port.type);
  }

  portTitle(port: NodePortSpec, dir: 'in' | 'out'): string {
    const typeLabel = port.accepts?.length ? `${port.type}[${port.accepts.join('|')}]` : port.type;
    return `${dir === 'in' ? 'Input' : 'Output'}: ${port.label} (${typeLabel})`;
  }

  isPendingSource(portName: string): boolean {
    const p = this.pendingConnectFrom();
    return Boolean(p && p.nodeId === this.node().id && p.portName === portName);
  }

  onOutputPortClick(ev: MouseEvent, portName: string): void {
    ev.stopPropagation();
    this.startConnect.emit({ nodeId: this.node().id, portName });
  }

  onInputPortClick(ev: MouseEvent, portName: string): void {
    ev.stopPropagation();
    if (this.pendingConnectFrom()) {
      this.completeConnect.emit({ nodeId: this.node().id, portName });
    }
  }
}
