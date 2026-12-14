import { DecimalPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  HostListener,
  OnDestroy,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { OutputClip } from '../core/models';
import { StudioApiService } from '../core/studio-api.service';
import { StudioFeedbackService } from '../core/studio-feedback.service';

@Component({
  selector: 'app-clip-picker-modal',
  standalone: true,
  imports: [FormsModule, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (open()) {
      <div class="picker-backdrop" (click)="close()">
        <div
          class="card picker-dialog"
          role="dialog"
          aria-modal="true"
          aria-labelledby="picker-title"
          data-testid="clip-picker-modal"
          (click)="$event.stopPropagation()">
          <div class="picker-head">
            <h3 id="picker-title">{{ title() }}</h3>
            <button type="button" class="btn sm" aria-label="Close clip picker" (click)="close()">✕</button>
          </div>

          <div class="picker-filters">
            <input
              type="search"
              class="input"
              data-testid="clip-picker-search"
              aria-label="Search clips"
              [ngModel]="search()"
              (ngModelChange)="onSearch($event)"
              placeholder="Search prompts, shot codes, or notes..." />
          </div>

          @if (loading() && clips().length === 0) {
            <div class="muted pad">Loading clips…</div>
          } @else if (clips().length === 0) {
            <div class="muted pad">No clips match your search.</div>
          } @else {
            <div class="picker-grid">
              @for (c of clips(); track c.id) {
                <button
                  type="button"
                  class="picker-item"
                  [attr.data-testid]="'clip-picker-item-' + c.id"
                  (click)="pick(c)">
                  <div class="thumb-box">
                    @if (c.mediaType === 'Image') {
                      <img [src]="c.mediaUrl || c.posterUrl" [alt]="c.prompt || 'Still'" loading="lazy" />
                    } @else {
                      <img [src]="c.posterUrl" [alt]="c.prompt || 'Video'" loading="lazy" />
                    }
                    <span class="badge type-badge" [class.accent]="c.mediaType === 'Image'">
                      {{ c.mediaType === 'Image' ? 'Still' : ((c.durationMs / 1000) | number:'1.1-1') + 's' }}
                    </span>
                  </div>
                  <div class="item-meta">
                    <div class="item-top">
                      <span class="badge sm" [class.ok]="c.status === 'Approved'">{{ c.status }}</span>
                      @if (c.shotCode) {
                        <span class="badge sm accent">{{ c.shotCode }}</span>
                      }
                    </div>
                    <div class="item-prompt" [title]="c.prompt">{{ c.prompt || c.id.slice(0, 8) }}</div>
                    <div class="muted">{{ c.width }}×{{ c.height }}</div>
                  </div>
                </button>
              }
            </div>
            @if (hasMore()) {
              <div class="load-more-row">
                <button
                  type="button"
                  class="btn sm"
                  data-testid="clip-picker-load-more"
                  [disabled]="loading()"
                  (click)="loadMore()">
                  {{ loading() ? 'Loading…' : 'Load more' }}
                </button>
              </div>
            }
          }
        </div>
      </div>
    }
  `,
  styles: [`
    .picker-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.78); z-index: 110;
      display: grid; place-items: center; padding: 18px;
    }
    .picker-dialog {
      width: min(880px, 100%); max-height: 85vh; display: flex; flex-direction: column; gap: 12px;
      overflow: hidden;
    }
    .picker-head { display: flex; justify-content: space-between; align-items: center; }
    h3 { margin: 0; font-size: 16px; }
    .picker-grid {
      display: grid; grid-template-columns: repeat(auto-fill, minmax(175px, 1fr)); gap: 10px;
      overflow-y: auto; padding-right: 4px;
    }
    .picker-item {
      text-align: left; padding: 8px; border-radius: 8px; border: 1px solid var(--border);
      background: var(--bg); display: flex; flex-direction: column; gap: 6px;
      &:hover { border-color: var(--accent); background: var(--surface-2); }
    }
    .thumb-box {
      position: relative; width: 100%; aspect-ratio: 16 / 9; border-radius: 6px; overflow: hidden; background: #000;
      img { width: 100%; height: 100%; object-fit: cover; display: block; }
    }
    .type-badge { position: absolute; bottom: 5px; right: 5px; font-size: 10px; }
    .item-meta { display: flex; flex-direction: column; gap: 4px; min-width: 0; }
    .item-top { display: flex; gap: 4px; flex-wrap: wrap; }
    .badge.sm { font-size: 10px; padding: 1px 6px; }
    .item-prompt {
      font-size: 12px; font-weight: 600; display: -webkit-box; -webkit-line-clamp: 2;
      -webkit-box-orient: vertical; overflow: hidden;
    }
    .muted { color: var(--muted); font-size: 11px; }
    .pad { padding: 24px; text-align: center; }
    .load-more-row { display: flex; justify-content: center; padding-top: 4px; }
  `],
})
export class ClipPickerModalComponent implements OnDestroy {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private searchTimer?: ReturnType<typeof setTimeout>;
  private requestSeq = 0;

  readonly open = input<boolean>(false);
  readonly title = input<string>('Select Clip');
  readonly materialKitId = input<string | undefined>(undefined);
  readonly shotArchetype = input<string | undefined>(undefined);
  readonly mediaType = input<string | undefined>(undefined);
  readonly limit = input<number>(48);

  readonly selected = output<OutputClip>();
  readonly closed = output<void>();

  readonly search = signal('');
  readonly clips = signal<OutputClip[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly hasMore = signal(false);
  readonly loading = signal(false);

  constructor() {
    effect(() => {
      if (this.open()) {
        this.search.set('');
        this.resetAndLoad();
      }
    });
  }

  ngOnDestroy(): void {
    if (this.searchTimer) clearTimeout(this.searchTimer);
  }

  onSearch(q: string): void {
    this.search.set(q);
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.resetAndLoad(), 250);
  }

  private resetAndLoad(): void {
    this.clips.set([]);
    this.nextCursor.set(null);
    this.hasMore.set(false);
    this.fetchPage(false);
  }

  loadMore(): void {
    const cur = this.nextCursor();
    if (!cur || this.loading()) return;
    this.fetchPage(true, cur);
  }

  private fetchPage(append: boolean, cursor?: string): void {
    const seq = ++this.requestSeq;
    this.loading.set(true);
    this.api.getClipsPaged({
      q: this.search().trim() || undefined,
      materialKitId: this.materialKitId() || undefined,
      shotArchetype: this.shotArchetype() || undefined,
      mediaType: this.mediaType() || undefined,
      cursor,
      limit: this.limit(),
    }).subscribe({
      next: res => {
        if (seq !== this.requestSeq) return;
        if (append) {
          this.clips.update(prev => {
            const seen = new Set(prev.map(x => x.id));
            return [...prev, ...res.items.filter(x => !seen.has(x.id))];
          });
        } else {
          this.clips.set(res.items);
        }
        this.nextCursor.set(res.nextCursor ?? null);
        this.hasMore.set(res.hasMore);
        this.loading.set(false);
      },
      error: e => {
        if (seq !== this.requestSeq) return;
        this.loading.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to load clips'));
      },
    });
  }

  pick(clip: OutputClip): void {
    this.selected.emit(clip);
  }

  close(): void {
    this.closed.emit();
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    if (this.open()) this.close();
  }
}
