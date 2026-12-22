import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { PipelineScope, PipelineStarterDto, WorkflowTemplate } from '../../core/models';
import {
  NodeCategory,
  NodeTypeDefinition,
  filterActiveTemplates,
  getVisibleStaticNodeTypes,
} from './node-type-registry';

@Component({
  selector: 'app-node-palette',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <aside class="palette" data-testid="node-palette">
      <div class="palette-head">
        <span class="palette-title">Nodes</span>
        <span class="badge">{{ scope() }}</span>
      </div>

      <input
        type="search"
        class="input palette-search"
        data-testid="node-palette-search"
        placeholder="Search nodes…"
        [ngModel]="query()"
        (ngModelChange)="query.set($event)" />

      <div class="palette-scroll">
        @for (cat of categories; track cat) {
          @if (cat === 'Active Templates') {
            @if (filteredTemplates().length > 0) {
              <section class="group">
                <button type="button" class="group-toggle" (click)="toggleGroup(cat)">
                  <span>{{ isCollapsed(cat) ? '▸' : '▾' }} {{ cat }}</span>
                  <span class="count">{{ filteredTemplates().length }}</span>
                </button>
                @if (!isCollapsed(cat)) {
                  <div class="group-items">
                    @for (tpl of filteredTemplates(); track tpl.id) {
                      <button
                        type="button"
                        class="node-item"
                        [attr.data-testid]="'palette-add-template-' + tpl.key"
                        (click)="addTemplate.emit(tpl)"
                        [title]="tpl.displayName + ' (v' + tpl.version + ')'">
                        <span class="item-name">{{ tpl.displayName }}</span>
                        <span class="item-tag tpl">v{{ tpl.version }}</span>
                      </button>
                    }
                  </div>
                }
              </section>
            }
          } @else {
            @if (itemsFor(cat).length > 0) {
              <section class="group">
                <button type="button" class="group-toggle" (click)="toggleGroup(cat)">
                  <span>{{ isCollapsed(cat) ? '▸' : '▾' }} {{ cat }}</span>
                  <span class="count">{{ itemsFor(cat).length }}</span>
                </button>
                @if (!isCollapsed(cat)) {
                  <div class="group-items">
                    @for (item of itemsFor(cat); track item.type) {
                      <button
                        type="button"
                        class="node-item"
                        [attr.data-testid]="'palette-add-' + item.type"
                        (click)="addStatic.emit(item.type)"
                        [title]="item.description">
                        <span class="item-name">{{ item.label }}</span>
                        <span class="item-tag">{{ item.shortTag }}</span>
                      </button>
                    }
                  </div>
                }
              </section>
            }
          }
        }
      </div>

      @if (starters().length > 0) {
        <div class="starters-box">
          <div class="starters-title">Starter Graphs</div>
          @for (s of starters(); track s.key) {
            <button
              type="button"
              class="starter-btn"
              [attr.data-testid]="'starter-load-' + s.key"
              (click)="selectStarter.emit(s)"
              [title]="s.description">
              {{ s.name }}
            </button>
          }
        </div>
      }
    </aside>
  `,
  styles: [`
    .palette {
      display: flex; flex-direction: column; height: 100%; min-height: 0;
      background: var(--surface); border-right: 1px solid var(--border); padding: 10px; gap: 8px;
    }
    .palette-head { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
    .palette-title { font-weight: 700; font-size: 13px; letter-spacing: 0.01em; }
    .palette-search { padding: 6px 9px; font-size: 12.5px; }
    .palette-scroll { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 6px; }
    .group-toggle {
      width: 100%; display: flex; justify-content: space-between; align-items: center;
      background: transparent; border: 0; padding: 4px 2px; font-size: 11.5px; font-weight: 600;
      color: var(--muted); text-transform: uppercase; letter-spacing: 0.04em;
    }
    .group-toggle:hover { color: var(--text); }
    .count { font-size: 11px; opacity: 0.7; }
    .group-items { display: flex; flex-direction: column; gap: 4px; margin-top: 2px; }
    .node-item {
      width: 100%; display: flex; align-items: center; justify-content: space-between; gap: 6px;
      padding: 6px 8px; border-radius: 7px; border: 1px solid var(--border);
      background: var(--surface-2); font-size: 12px; text-align: left;
      transition: border-color 0.12s, background 0.12s;
    }
    .node-item:hover { border-color: var(--accent); background: #232a3d; }
    .item-name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .item-tag {
      font-size: 9.5px; font-weight: 700; padding: 1px 5px; border-radius: 4px;
      background: rgba(255, 255, 255, 0.07); color: var(--muted); flex-shrink: 0;
    }
    .item-tag.tpl { color: #c4b5fd; background: rgba(124, 92, 255, 0.18); }
    .starters-box {
      border-top: 1px solid var(--border); padding-top: 8px;
      display: flex; flex-direction: column; gap: 4px;
    }
    .starters-title { font-size: 11px; font-weight: 600; color: var(--muted); text-transform: uppercase; letter-spacing: 0.04em; }
    .starter-btn {
      text-align: left; font-size: 11.5px; padding: 5px 8px; border-radius: 6px;
      border: 1px dashed var(--border); background: transparent; color: var(--text);
    }
    .starter-btn:hover { border-color: var(--cyan); color: var(--cyan); }
  `],
})
export class NodePaletteComponent {
  readonly scope = input.required<PipelineScope>();
  readonly templates = input<WorkflowTemplate[]>([]);
  readonly starters = input<PipelineStarterDto[]>([]);

  readonly addStatic = output<string>();
  readonly addTemplate = output<WorkflowTemplate>();
  readonly selectStarter = output<PipelineStarterDto>();

  readonly categories: readonly NodeCategory[] = [
    'Sources',
    'Active Templates',
    'Media & FFmpeg',
    'Context',
    'Outputs & Sinks',
  ];

  readonly query = signal('');
  private readonly collapsed = signal<Record<string, boolean>>({});

  readonly visibleStatics = computed(() => {
    const q = this.query().trim().toLowerCase();
    const list = getVisibleStaticNodeTypes(this.scope());
    if (!q) return list;
    return list.filter(
      d =>
        d.label.toLowerCase().includes(q) ||
        d.type.toLowerCase().includes(q) ||
        d.description.toLowerCase().includes(q),
    );
  });

  readonly filteredTemplates = computed(() => {
    const q = this.query().trim().toLowerCase();
    const active = filterActiveTemplates(this.templates());
    if (!q) return active;
    return active.filter(t => t.displayName.toLowerCase().includes(q) || t.key.toLowerCase().includes(q));
  });

  itemsFor(cat: NodeCategory): NodeTypeDefinition[] {
    return this.visibleStatics().filter(d => d.category === cat);
  }

  isCollapsed(cat: string): boolean {
    return Boolean(this.collapsed()[cat]);
  }

  toggleGroup(cat: string): void {
    this.collapsed.update(prev => ({ ...prev, [cat]: !prev[cat] }));
  }
}
