import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  BindableRefOption,
  EditableBinding,
  EditableOutput,
  ParsedDescriptorModel,
  WorkflowNodeInfo,
} from './template-workflow.utils';

@Component({
  selector: 'app-template-visual-builder',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="vb-root">
      <div class="vb-meta">
        <div class="field">
          <label for="vb-key">Key (slug)</label>
          <input
            id="vb-key"
            class="input"
            [ngModel]="model().key"
            (ngModelChange)="patchMeta({ key: $event })"
            placeholder="e.g. minimax-i2v" />
        </div>
        <div class="field">
          <label for="vb-name">Display Name</label>
          <input
            id="vb-name"
            class="input"
            [ngModel]="model().displayName ?? ''"
            (ngModelChange)="patchMeta({ displayName: $event })"
            placeholder="e.g. MiniMax H3 I2V" />
        </div>
        <div class="field">
          <label for="vb-kind">Kind</label>
          <select
            id="vb-kind"
            class="input"
            [ngModel]="model().kind"
            (ngModelChange)="patchMeta({ kind: $event })">
            <option value="t2v">t2v (Text to Video)</option>
            <option value="i2v">i2v (Image to Video)</option>
            <option value="r2v">r2v (Reference to Video)</option>
            <option value="other">other (Image / Custom)</option>
          </select>
        </div>
      </div>

      <div class="vb-section">
        <div class="sec-head">
          <h4>Parameters ({{ model().bindings.length }})</h4>
          <button type="button" class="btn sm primary" (click)="addBinding()">+ Add Parameter</button>
        </div>
        <div class="vb-list">
          @for (b of model().bindings; track $index; let i = $index) {
            <div class="vb-item">
              <div class="vb-row">
                <span class="type-pill">{{ b.type }}</span>
                <input
                  class="input sm-in"
                  [ngModel]="b.label ?? ''"
                  (ngModelChange)="patchBinding(i, { label: $event || undefined })"
                  placeholder="Label (e.g. Prompt)"
                  aria-label="Binding label" />
                <input
                  class="input sm-in mono"
                  [ngModel]="b.name"
                  (ngModelChange)="patchBinding(i, { name: $event })"
                  placeholder="key (e.g. prompt)"
                  aria-label="Binding name" />
                <select
                  class="input sm-in type-sel"
                  [ngModel]="b.type"
                  (ngModelChange)="onBindingTypeChange(i, $event)"
                  aria-label="Binding type">
                  <option value="text">text</option>
                  <option value="string">string</option>
                  <option value="int">int</option>
                  <option value="float">float</option>
                  <option value="seed">seed</option>
                  <option value="enum">enum</option>
                  <option value="bool">bool</option>
                  <option value="media">media</option>
                </select>
                <label class="chk">
                  <input
                    type="checkbox"
                    [ngModel]="!!b.required"
                    (ngModelChange)="patchBinding(i, { required: $event })" />
                  Req
                </label>
                <button
                  type="button"
                  class="btn sm danger"
                  (click)="removeBinding(i)"
                  [disabled]="model().bindings.length <= 1"
                  title="Remove parameter">
                  ×
                </button>
              </div>
              <div class="vb-row sub-row">
                @if (workflowNodes().length > 0) {
                  <select
                    class="input sm-in"
                    [ngModel]="primaryRef(b)"
                    (ngModelChange)="setPrimaryRef(i, $event)"
                    aria-label="Target node input">
                    <option value="">— Pick Target Node.Input —</option>
                    @for (node of workflowNodes(); track node.id) {
                      <optgroup [label]="'#' + node.id + ' ' + node.classType">
                        @for (inp of node.inputs; track inp.key) {
                          @if (!inp.isLink) {
                            <option [value]="inp.ref">{{ inp.ref }} ({{ inp.valuePreview }})</option>
                          }
                        }
                      </optgroup>
                    }
                  </select>
                } @else if (bindableRefs().length > 0) {
                  <select
                    class="input sm-in"
                    [ngModel]="primaryRef(b)"
                    (ngModelChange)="setPrimaryRef(i, $event)"
                    aria-label="Target node input">
                    <option value="">— Select workflow node.input —</option>
                    @for (opt of bindableRefs(); track opt.ref) {
                      <option [value]="opt.ref">{{ opt.label }}</option>
                    }
                  </select>
                }
                <input
                  class="input sm-in mono"
                  [ngModel]="primaryRef(b)"
                  (ngModelChange)="setPrimaryRef(i, $event)"
                  placeholder="Target ref (e.g. 1.text)"
                  aria-label="Target ref" />
                @if (b.type === 'media') {
                  <select
                    class="input sm-in"
                    [ngModel]="b.media?.accepts?.[0] ?? 'Image'"
                    (ngModelChange)="patchMediaAccepts(i, $event)"
                    aria-label="Media type">
                    <option value="Image">Accepts: Image</option>
                    <option value="Video">Accepts: Video</option>
                    <option value="Audio">Accepts: Audio</option>
                  </select>
                } @else {
                  <input
                    class="input sm-in"
                    [ngModel]="b.default ?? ''"
                    (ngModelChange)="patchDefault(i, b.type, $event)"
                    placeholder="Default value"
                    aria-label="Default value" />
                }
              </div>
            </div>
          }
        </div>
      </div>

      <div class="vb-section">
        <div class="sec-head">
          <h4>Outputs ({{ model().outputs.length }})</h4>
          <button type="button" class="btn sm" (click)="addOutput()">+ Add Output</button>
        </div>
        <div class="vb-list">
          @for (o of model().outputs; track $index; let i = $index) {
            <div class="vb-row">
              <input
                class="input sm-in"
                [ngModel]="o.name"
                (ngModelChange)="patchOutput(i, { name: $event })"
                placeholder="name (e.g. video)"
                aria-label="Output name" />
              <select
                class="input sm-in"
                [ngModel]="o.mediaType"
                (ngModelChange)="patchOutput(i, { mediaType: $event })"
                aria-label="Output media type">
                <option value="Video">Video</option>
                <option value="Image">Image</option>
                <option value="Audio">Audio</option>
              </select>
              <input
                class="input sm-in mono"
                [ngModel]="o.node?.id ?? ''"
                (ngModelChange)="patchOutputNodeId(i, $event)"
                placeholder="Node ID (e.g. 5)"
                aria-label="Output node ID" />
              <label class="chk">
                <input
                  type="checkbox"
                  [ngModel]="o.primary !== false"
                  (ngModelChange)="patchOutput(i, { primary: $event })" />
                Primary
              </label>
              <button
                type="button"
                class="btn sm danger"
                (click)="removeOutput(i)"
                [disabled]="model().outputs.length <= 1"
                title="Remove output">
                ×
              </button>
            </div>
          }
        </div>
      </div>
    </div>
  `,
  styles: [`
    .vb-root { display: flex; flex-direction: column; gap: 12px; }
    .vb-meta { display: grid; grid-template-columns: 1fr 1fr 1fr; gap: 8px; }
    @media (max-width: 720px) { .vb-meta { grid-template-columns: 1fr; } }
    .field { display: flex; flex-direction: column; gap: 4px; }
    .field label { font-size: 11px; color: var(--muted); font-weight: 600; }
    .vb-section { background: var(--bg); border: 1px solid var(--border); border-radius: 8px; padding: 10px; }
    .sec-head { display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px; }
    .sec-head h4 { margin: 0; font-size: 12px; color: var(--muted); text-transform: uppercase; letter-spacing: 0.04em; }
    .vb-list { display: flex; flex-direction: column; gap: 8px; }
    .vb-item {
      display: flex; flex-direction: column; gap: 6px; padding: 8px;
      background: var(--surface); border-radius: 7px; border: 1px solid var(--border);
    }
    .type-pill {
      padding: 2px 7px; border-radius: 4px; font-size: 11px; font-weight: 600;
      font-family: ui-monospace, SFMono-Regular, Consolas, monospace;
      background: rgba(124, 92, 255, 0.16); color: #c4b5fd; border: 1px solid rgba(124, 92, 255, 0.35);
    }
    .type-sel { flex: 0 1 95px; }
    .vb-row { display: flex; gap: 6px; align-items: center; flex-wrap: wrap; }
    .sub-row { padding-left: 6px; }
    .sm-in { flex: 1 1 110px; padding: 5px 8px; font-size: 12px; }
    .mono { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; }
    .chk { display: inline-flex; align-items: center; gap: 4px; font-size: 12px; color: var(--muted); white-space: nowrap; }
  `],
})
export class TemplateVisualBuilderComponent {
  readonly model = input.required<ParsedDescriptorModel>();
  readonly bindableRefs = input<BindableRefOption[]>([]);
  readonly workflowNodes = input<WorkflowNodeInfo[]>([]);
  readonly modelChange = output<ParsedDescriptorModel>();

  patchMeta(patch: Partial<ParsedDescriptorModel>): void {
    this.modelChange.emit({ ...this.model(), ...patch });
  }

  addBinding(): void {
    const nextIdx = this.model().bindings.length + 1;
    const next: EditableBinding = {
      name: `param_${nextIdx}`,
      label: `Parameter ${nextIdx}`,
      type: 'string',
      required: false,
      targets: [],
    };
    this.modelChange.emit({ ...this.model(), bindings: [...this.model().bindings, next] });
  }

  removeBinding(idx: number): void {
    const bindings = this.model().bindings.filter((_, i) => i !== idx);
    this.modelChange.emit({ ...this.model(), bindings });
  }

  patchBinding(idx: number, patch: Partial<EditableBinding>): void {
    const bindings = this.model().bindings.map((b, i) => (i === idx ? { ...b, ...patch } : b));
    this.modelChange.emit({ ...this.model(), bindings });
  }

  onBindingTypeChange(idx: number, type: EditableBinding['type']): void {
    const current = this.model().bindings[idx];
    const patch: Partial<EditableBinding> = { type };
    if (type === 'media' && !current.media) {
      patch.media = { accepts: ['Image'], cardinality: { min: current.required ? 1 : 0, max: 1 } };
    }
    this.patchBinding(idx, patch);
  }

  primaryRef(b: EditableBinding): string {
    return b.targets?.[0]?.ref ?? '';
  }

  setPrimaryRef(idx: number, ref: string): void {
    const trimmed = ref.trim();
    const existing = this.model().bindings[idx].targets ?? [];
    const rest = existing.slice(1);
    const targets = trimmed ? [{ ...existing[0], ref: trimmed }, ...rest] : rest;
    this.patchBinding(idx, { targets });
  }

  patchMediaAccepts(idx: number, mediaType: 'Image' | 'Video' | 'Audio'): void {
    const current = this.model().bindings[idx];
    this.patchBinding(idx, {
      media: {
        accepts: [mediaType],
        cardinality: current.media?.cardinality ?? { min: current.required ? 1 : 0, max: 1 },
      },
    });
  }

  patchDefault(idx: number, type: EditableBinding['type'], raw: string): void {
    if (raw === '') {
      this.patchBinding(idx, { default: undefined });
      return;
    }
    let val: unknown = raw;
    if (type === 'int' || type === 'seed') {
      const n = Number.parseInt(raw, 10);
      if (!Number.isNaN(n)) val = n;
    } else if (type === 'float') {
      const n = Number.parseFloat(raw);
      if (!Number.isNaN(n)) val = n;
    } else if (type === 'bool') {
      val = raw === 'true' || raw === '1';
    }
    this.patchBinding(idx, { default: val });
  }

  addOutput(): void {
    const nextIdx = this.model().outputs.length + 1;
    const next: EditableOutput = {
      name: `output_${nextIdx}`,
      mediaType: 'Video',
      node: { id: '' },
      type: 'output',
      pick: 'last',
      primary: false,
    };
    this.modelChange.emit({ ...this.model(), outputs: [...this.model().outputs, next] });
  }

  removeOutput(idx: number): void {
    const outputs = this.model().outputs.filter((_, i) => i !== idx);
    this.modelChange.emit({ ...this.model(), outputs });
  }

  patchOutput(idx: number, patch: Partial<EditableOutput>): void {
    const outputs = this.model().outputs.map((o, i) => (i === idx ? { ...o, ...patch } : o));
    this.modelChange.emit({ ...this.model(), outputs });
  }

  patchOutputNodeId(idx: number, id: string): void {
    const current = this.model().outputs[idx];
    this.patchOutput(idx, { node: { ...current.node, id: id.trim() || undefined } });
  }
}
