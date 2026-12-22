import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  ViewChild,
  computed,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { QuickAddCandidate } from './node-type-registry';

@Component({
  selector: 'app-node-quick-add',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div
      class="quick-add"
      role="dialog"
      aria-label="Quick add node"
      data-testid="node-quick-add"
      [style.left.px]="x()"
      [style.top.px]="y()"
      (click)="$event.stopPropagation()"
      (keydown)="onKeydown($event)">
      <div class="qa-head">
        <span>{{ headerLabel() }}</span>
        <button type="button" class="qa-close" aria-label="Close quick add" (click)="closed.emit()">✕</button>
      </div>
      <input
        #searchInput
        type="search"
        class="input qa-search"
        data-testid="node-quick-add-search"
        placeholder="Search nodes…"
        aria-label="Search nodes to add"
        [ngModel]="query()"
        (ngModelChange)="onQueryChange($event)" />
      <div class="qa-list" role="listbox" aria-label="Matching nodes">
        @for (item of filtered(); track item.key; let idx = $index) {
          <button
            type="button"
            class="qa-item"
            role="option"
            [attr.aria-selected]="idx === activeIndex()"
            [class.active]="idx === activeIndex()"
            [attr.data-testid]="'quick-add-item-' + item.key"
            (mouseenter)="activeIndex.set(idx)"
            (click)="picked.emit(item)">
            <span class="qa-name">{{ item.label }}</span>
            <span class="qa-tag">
              @if (item.matchedInputPort) { → {{ item.matchedInputPort }} } @else { {{ item.tag }} }
            </span>
          </button>
        } @empty {
          <div class="qa-empty">No matching compatible nodes</div>
        }
      </div>
    </div>
  `,
  styles: [`
    .quick-add{position:absolute;z-index:50;width:260px;max-height:320px;display:flex;flex-direction:column;gap:6px;padding:8px;border-radius:10px;background:var(--surface);border:1px solid var(--accent);box-shadow:0 16px 36px rgba(0,0,0,.6)}
    .qa-head{display:flex;align-items:center;justify-content:space-between;font-size:11px;font-weight:700;color:var(--muted);text-transform:uppercase;letter-spacing:.04em}
    .qa-close{background:transparent;border:0;color:var(--muted);font-size:12px;padding:0 4px}
    .qa-close:hover{color:var(--text)}
    .qa-search{padding:6px 8px;font-size:12.5px}
    .qa-list{display:flex;flex-direction:column;gap:3px;overflow-y:auto;max-height:220px}
    .qa-item{display:flex;align-items:center;justify-content:space-between;gap:8px;width:100%;padding:6px 8px;border-radius:6px;border:1px solid transparent;background:var(--surface-2);font-size:12px;text-align:left}
    .qa-item.active,.qa-item:hover{border-color:var(--accent);background:#232a3d}
    .qa-name{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
    .qa-tag{font-size:10px;color:var(--cyan);flex-shrink:0}
    .qa-empty{font-size:12px;color:var(--muted);padding:10px 6px;text-align:center}
  `],
})
export class NodeQuickAddComponent implements AfterViewInit {
  @ViewChild('searchInput') private searchInput?: ElementRef<HTMLInputElement>;

  readonly candidates = input<QuickAddCandidate[]>([]);
  readonly x = input(120);
  readonly y = input(120);
  readonly headerLabel = input('Quick Add Node');

  readonly picked = output<QuickAddCandidate>();
  readonly closed = output<void>();

  readonly query = signal('');
  readonly activeIndex = signal(0);

  readonly filtered = computed(() => {
    const q = this.query().trim().toLowerCase();
    const list = this.candidates();
    if (!q) return list;
    return list.filter(
      c => c.label.toLowerCase().includes(q) || c.key.toLowerCase().includes(q) || c.description.toLowerCase().includes(q),
    );
  });

  ngAfterViewInit(): void {
    setTimeout(() => this.searchInput?.nativeElement.focus(), 0);
  }

  onQueryChange(val: string): void {
    this.query.set(val);
    this.activeIndex.set(0);
  }

  onKeydown(ev: KeyboardEvent): void {
    const list = this.filtered();
    if (ev.key === 'Escape') {
      ev.preventDefault();
      ev.stopPropagation();
      this.closed.emit();
      return;
    }
    if (ev.key === 'ArrowDown') {
      ev.preventDefault();
      if (list.length > 0) this.activeIndex.update(i => (i + 1) % list.length);
      return;
    }
    if (ev.key === 'ArrowUp') {
      ev.preventDefault();
      if (list.length > 0) this.activeIndex.update(i => (i - 1 + list.length) % list.length);
      return;
    }
    if (ev.key === 'Enter' && list.length > 0) {
      ev.preventDefault();
      const idx = Math.min(this.activeIndex(), list.length - 1);
      this.picked.emit(list[idx]);
    }
  }
}
