import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  Asset,
  FilmSequenceSummary,
  JobProgressEvent,
  OutputClip,
  QueueJob,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import {
  gridMinColumnPx,
  normalizeAspectProfile,
  shouldContainInFrame,
} from '../../shared/aspect-frame.utils';
import { SceneBulkToolbarComponent } from './scene-bulk-toolbar.component';

type TakeFilter = 'all' | 'Image' | 'Video' | 'Approved';
type ViewMode = 'grouped' | 'lanes' | 'flat';
type SortOrder = 'story' | 'newest';

const SHOT_COLLATOR = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });

export interface ShotLaneGroup {
  shotCode: string;
  items: OutputClip[];
  jobs: QueueJob[];
}

@Component({
  selector: 'app-scene-take-board',
  standalone: true,
  imports: [FormsModule, SceneBulkToolbarComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card">
      <div class="head-row">
        <div class="title-row">
          <h3>Shot & Take Board ({{ filteredClips().length }})</h3>
          @if (visibleJobs().length > 0) {
            <span class="badge accent" data-testid="sb-active-renders-badge">
              ⟳ {{ visibleJobs().length }} rendering / queued
            </span>
          }
          <div class="pill-group" role="group" aria-label="Filter takes">
            <button type="button" class="btn sm" [class.primary]="filter() === 'all'" data-testid="sb-filter-all" (click)="filter.set('all')">
              All ({{ clips().length }})
            </button>
            <button type="button" class="btn sm" [class.primary]="filter() === 'Image'" data-testid="sb-filter-stills" (click)="filter.set('Image')">
              Stills ({{ stillCount() }})
            </button>
            <button type="button" class="btn sm" [class.primary]="filter() === 'Video'" data-testid="sb-filter-video" (click)="filter.set('Video')">
              Video ({{ videoCount() }})
            </button>
            <button type="button" class="btn sm" [class.primary]="filter() === 'Approved'" data-testid="sb-filter-approved" (click)="filter.set('Approved')">
              Approved ({{ approvedCount() }})
            </button>
          </div>
          @if (filteredClips().length > 0) {
            <button type="button" class="btn sm" data-testid="sb-select-all-btn" (click)="toggleSelectAllVisible()">
              {{ allVisibleSelected() ? 'Deselect All' : 'Select All (' + filteredClips().length + ')' }}
            </button>
          }
        </div>

        <div class="view-toggle" role="group" aria-label="Take layout">
          <select
            class="input sm-aspect-sel"
            aria-label="Frame aspect ratio"
            data-testid="sb-aspect-override"
            [ngModel]="aspectOverride()"
            (ngModelChange)="aspectOverride.set($event)">
            <option value="">Board ({{ normalizedBoardAspect() }})</option>
            <option value="9:16">9:16 Vertical</option>
            <option value="16:9">16:9 Widescreen</option>
            <option value="2.39:1">2.39:1 Scope</option>
            <option value="1.85:1">1.85:1 Flat</option>
            <option value="1:1">1:1 Square</option>
          </select>
          <button
            type="button"
            class="btn sm"
            [class.primary]="showSafeGuides()"
            data-testid="sb-safe-guides-btn"
            (click)="showSafeGuides.set(!showSafeGuides())">
            Guides
          </button>
          <button
            type="button"
            class="btn sm"
            [class.primary]="sortOrder() === 'story'"
            data-testid="sb-sort-story"
            title="Sort shots in ascending story order (010, 020, 030...)"
            (click)="sortOrder.set('story')">
            Story ↑
          </button>
          <button
            type="button"
            class="btn sm"
            [class.primary]="sortOrder() === 'newest'"
            data-testid="sb-sort-newest"
            title="Sort newest takes first"
            (click)="sortOrder.set('newest')">
            Newest
          </button>
          <button type="button" class="btn sm" [class.primary]="viewMode() === 'grouped'" data-testid="sb-view-grouped" (click)="viewMode.set('grouped')">
            By Shot
          </button>
          <button type="button" class="btn sm" [class.primary]="viewMode() === 'lanes'" data-testid="sb-view-lanes" (click)="viewMode.set('lanes')">
            Lanes
          </button>
          <button type="button" class="btn sm" [class.primary]="viewMode() === 'flat'" data-testid="sb-view-flat" (click)="viewMode.set('flat')">
            Flat Grid
          </button>
        </div>
      </div>

      <app-scene-bulk-toolbar
        [selectedCount]="selectedIds().length"
        (bulkStatus)="applyBulkStatus($event)"
        (autoNumberShots)="applyBulkAutoNumber()"
        (compareSelected)="openBulkCompare()"
        (cutSequenceFromSelected)="cutSequenceWithIds.emit(selectedIds())"
        (clearSelection)="selectedIds.set([])" />

      @if (clips().length === 0 && visibleJobs().length === 0) {
        <div class="empty-takes" data-testid="sb-empty-takes">
          <p class="muted">No takes for this scene yet.</p>
          <p class="muted">1. Add a Lookbook reference above (optional) → 2. Pick a workflow & beats → 3. Click <strong>Queue Takes</strong> or <strong>Import External Take</strong>.</p>
        </div>
      } @else if (filteredClips().length === 0 && visibleJobs().length === 0) {
        <p class="muted">No takes match the selected filter.</p>
      } @else {
        <div
          data-testid="sb-mood-grid"
          [attr.data-aspect]="effectiveAspect()"
          [style.--grid-min.px]="gridMinCol()"
          [style.--shot-min.px]="shotStackMinCol()">
          @if (viewMode() === 'grouped') {
            <div class="shot-stack-grid" data-testid="sb-shot-stack-grid">
              @for (grp of groupedClips(); track grp.shotCode) {
                @let expanded = isShotExpanded(grp);
                @let multi = grp.items.length > 1;
                @let visibleItems = visibleShotItems(grp, expanded);
                <div
                  class="shot-group shot-cell"
                  [class.expanded]="expanded"
                  [class.is-stack]="multi && !expanded"
                  [attr.data-testid]="'sb-shot-lane-' + grp.shotCode">
                  <div class="shot-cell-head">
                    <div class="lane-left">
                      <span class="badge accent" data-testid="sb-shot-lane-code">{{ grp.shotCode }}</span>
                      @if (multi) {
                        <button
                          type="button"
                          class="btn sm stack-pill"
                          [class.primary]="expanded"
                          [attr.data-testid]="'sb-stack-toggle-' + grp.shotCode"
                          (click)="toggleShotExpanded(grp.shotCode)">
                          {{ expanded ? 'Collapse ▴ (' + grp.items.length + ')' : grp.items.length + ' takes ▾' }}
                        </button>
                      }
                      @if (grp.jobs.length > 0) {
                        <span class="badge">{{ grp.jobs.length }} in flight</span>
                      }
                    </div>
                    <div class="lane-actions">
                      @if (grp.items.length >= 2) {
                        <button
                          type="button"
                          class="btn sm"
                          [attr.data-testid]="'sb-compare-lane-' + grp.shotCode"
                          title="Compare takes A/B"
                          (click)="compareTakes.emit(grp.items)">
                          ⊞ A/B
                        </button>
                        @if (expanded) {
                          <button
                            type="button"
                            class="btn sm"
                            [attr.data-testid]="'sb-approve-lane-' + grp.shotCode"
                            (click)="approveAllInLane(grp.items)">
                            Approve Shot ({{ grp.items.length }})
                          </button>
                        }
                      }
                    </div>
                  </div>

                  <div [class]="expanded ? 'mood-grid' : 'shot-single-slot'">
                    @for (j of grp.jobs; track j.id) {
                      <article class="mood-card rendering-card" [attr.data-testid]="'sb-rendering-card-' + j.id">
                        <div class="mood-media rendering-frame">
                          <div class="rendering-center">
                            <span class="badge accent">{{ jobStatusLabel(j) }}</span>
                            @if (jobProgress(j.id); as prog) {
                              <div class="prog-bar">
                                <div class="prog-fill" [style.width.%]="prog.overallPct || 10"></div>
                              </div>
                              <span class="prog-meta">
                                Step {{ prog.step }}/{{ prog.maxStep }}
                                @if (prog.etaSec != null) { · ETA ~{{ prog.etaSec }}s }
                              </span>
                            } @else {
                              <span class="prog-meta">Waiting for GPU slot…</span>
                            }
                          </div>
                        </div>
                        <div class="mood-meta">
                          <div class="b-top">
                            @if (j.shotCode) { <span class="badge accent">{{ j.shotCode }}</span> }
                            <span class="muted">{{ j.templateName || j.templateKey || 'Workflow' }}</span>
                          </div>
                          <div class="clip-prompt" [title]="j.prompt || j.label || ''">{{ j.prompt || j.label || 'Generating take…' }}</div>
                        </div>
                      </article>
                    }

                    @for (c of visibleItems; track c.id) {
                      @if (c) {
                        <article class="mood-card" [class.selected-card]="isSelected(c.id)" [attr.data-testid]="'sb-clip-' + c.id">
                          <div class="mood-media clickable" [class.contain-media]="shouldContain(c)" (click)="openTheatre.emit(c.id)">
                            @if (c.mediaType === 'Image') {
                              <img [src]="c.mediaUrl || c.videoUrl" [alt]="c.prompt" />
                            } @else {
                              <video [src]="c.videoUrl" [poster]="c.posterUrl" muted loop playsinline preload="metadata"></video>
                            }
                            @if (showSafeGuides()) {
                              <div class="safe-guides-overlay" data-testid="safe-guides-overlay"></div>
                            }
                            <button
                              type="button"
                              class="sel-check"
                              [class.checked]="isSelected(c.id)"
                              [attr.data-testid]="'sb-select-' + c.id"
                              aria-label="Select take"
                              (click)="toggleSelect(c.id, $event)">
                              {{ isSelected(c.id) ? '✓' : '' }}
                            </button>
                            <span class="badge status-tag" [class.ok]="c.status === 'Approved'">{{ c.status }}</span>
                            <span class="badge type-tag">
                              {{ c.templateKey === '__external-import' ? 'Imported ' : '' }}{{ c.mediaType === 'Image' ? 'Still' : 'Video' }}
                            </span>
                          </div>
                          <div class="mood-meta">
                            <div class="b-top">
                              @if (c.shotCode) { <span class="badge accent">{{ c.shotCode }}</span> }
                              <span class="muted">{{ c.width }}×{{ c.height }}</span>
                            </div>
                            <div class="clip-prompt" [title]="c.prompt">{{ c.prompt }}</div>
                            <div class="mood-btns">
                              <button type="button" class="btn sm" [class.primary]="c.status === 'Starred'" title="Star" (click)="setStatus(c, 'Starred')">★</button>
                              <button type="button" class="btn sm primary" (click)="setStatus(c, 'Approved')">✓ Approve</button>
                              @if (c.mediaType === 'Image') {
                                <button
                                  type="button"
                                  class="btn sm"
                                  [attr.data-testid]="'sb-animate-' + c.id"
                                  title="Promote still and animate with I2V"
                                  (click)="animateStill.emit(c)">
                                  Animate (I2V)
                                </button>
                              }
                              @if (sequences().length > 0) {
                                <select
                                  class="input seq-quick-add"
                                  aria-label="Add take to sequence"
                                  [ngModel]="''"
                                  (ngModelChange)="onQuickAddToSeq(c, $event)">
                                  <option value="">+ Seq…</option>
                                  @for (seq of sequences(); track seq.id) {
                                    <option [value]="seq.id">{{ seq.title }}</option>
                                  }
                                </select>
                              }
                            </div>
                          </div>
                        </article>
                      }
                    }
                  </div>
                </div>
              }
            </div>
          } @else if (viewMode() === 'lanes') {
            <div class="shot-groups">
              @for (grp of groupedClips(); track grp.shotCode) {
                <div class="shot-group" [attr.data-testid]="'sb-shot-lane-' + grp.shotCode">
                  <div class="shot-group-head">
                    <div class="lane-left">
                      <span class="badge accent" data-testid="sb-shot-lane-code">{{ grp.shotCode }}</span>
                      <span class="muted">{{ grp.items.length }} take(s)</span>
                      @if (grp.jobs.length > 0) {
                        <span class="badge">{{ grp.jobs.length }} in flight</span>
                      }
                    </div>
                    <div class="lane-actions">
                      @if (grp.items.length >= 2) {
                        <button
                          type="button"
                          class="btn sm"
                          [attr.data-testid]="'sb-compare-lane-' + grp.shotCode"
                          (click)="compareTakes.emit(grp.items)">
                          ⊞ Compare A/B
                        </button>
                        <button
                          type="button"
                          class="btn sm"
                          [attr.data-testid]="'sb-approve-lane-' + grp.shotCode"
                          (click)="approveAllInLane(grp.items)">
                          Approve Shot ({{ grp.items.length }})
                        </button>
                      }
                    </div>
                  </div>
                  <div class="mood-grid">
                    @for (j of grp.jobs; track j.id) {
                      <article class="mood-card rendering-card" [attr.data-testid]="'sb-rendering-card-' + j.id">
                        <div class="mood-media rendering-frame">
                          <div class="rendering-center">
                            <span class="badge accent">{{ jobStatusLabel(j) }}</span>
                            @if (jobProgress(j.id); as prog) {
                              <div class="prog-bar">
                                <div class="prog-fill" [style.width.%]="prog.overallPct || 10"></div>
                              </div>
                              <span class="prog-meta">
                                Step {{ prog.step }}/{{ prog.maxStep }}
                                @if (prog.etaSec != null) { · ETA ~{{ prog.etaSec }}s }
                              </span>
                            } @else {
                              <span class="prog-meta">Waiting for GPU slot…</span>
                            }
                          </div>
                        </div>
                        <div class="mood-meta">
                          <div class="b-top">
                            @if (j.shotCode) { <span class="badge accent">{{ j.shotCode }}</span> }
                            <span class="muted">{{ j.templateName || j.templateKey || 'Workflow' }}</span>
                          </div>
                          <div class="clip-prompt" [title]="j.prompt || j.label || ''">{{ j.prompt || j.label || 'Generating take…' }}</div>
                        </div>
                      </article>
                    }

                    @for (c of grp.items; track c.id) {
                      <article class="mood-card" [class.selected-card]="isSelected(c.id)" [attr.data-testid]="'sb-clip-' + c.id">
                        <div class="mood-media clickable" [class.contain-media]="shouldContain(c)" (click)="openTheatre.emit(c.id)">
                          @if (c.mediaType === 'Image') {
                            <img [src]="c.mediaUrl || c.videoUrl" [alt]="c.prompt" />
                          } @else {
                            <video [src]="c.videoUrl" [poster]="c.posterUrl" muted loop playsinline preload="metadata"></video>
                          }
                          @if (showSafeGuides()) {
                            <div class="safe-guides-overlay" data-testid="safe-guides-overlay"></div>
                          }
                          <button
                            type="button"
                            class="sel-check"
                            [class.checked]="isSelected(c.id)"
                            [attr.data-testid]="'sb-select-' + c.id"
                            aria-label="Select take"
                            (click)="toggleSelect(c.id, $event)">
                            {{ isSelected(c.id) ? '✓' : '' }}
                          </button>
                          <span class="badge status-tag" [class.ok]="c.status === 'Approved'">{{ c.status }}</span>
                          <span class="badge type-tag">
                            {{ c.templateKey === '__external-import' ? 'Imported ' : '' }}{{ c.mediaType === 'Image' ? 'Still' : 'Video' }}
                          </span>
                        </div>
                        <div class="mood-meta">
                          <div class="b-top">
                            @if (c.shotCode) { <span class="badge accent">{{ c.shotCode }}</span> }
                            <span class="muted">{{ c.width }}×{{ c.height }}</span>
                          </div>
                          <div class="clip-prompt" [title]="c.prompt">{{ c.prompt }}</div>
                          <div class="mood-btns">
                            <button type="button" class="btn sm" [class.primary]="c.status === 'Starred'" title="Star" (click)="setStatus(c, 'Starred')">★</button>
                            <button type="button" class="btn sm primary" (click)="setStatus(c, 'Approved')">✓ Approve</button>
                            @if (c.mediaType === 'Image') {
                              <button
                                type="button"
                                class="btn sm"
                                [attr.data-testid]="'sb-animate-' + c.id"
                                title="Promote still and animate with I2V"
                                (click)="animateStill.emit(c)">
                                Animate (I2V)
                              </button>
                            }
                            @if (sequences().length > 0) {
                              <select
                                class="input seq-quick-add"
                                aria-label="Add take to sequence"
                                [ngModel]="''"
                                (ngModelChange)="onQuickAddToSeq(c, $event)">
                                <option value="">+ Seq…</option>
                                @for (seq of sequences(); track seq.id) {
                                  <option [value]="seq.id">{{ seq.title }}</option>
                                }
                              </select>
                            }
                          </div>
                        </div>
                      </article>
                    }
                  </div>
                </div>
              }
            </div>
          } @else {
            <div class="mood-grid">
              @for (j of visibleJobs(); track j.id) {
                <article class="mood-card rendering-card" [attr.data-testid]="'sb-rendering-card-' + j.id">
                  <div class="mood-media rendering-frame">
                    <div class="rendering-center">
                      <span class="badge accent">{{ jobStatusLabel(j) }}</span>
                      @if (jobProgress(j.id); as prog) {
                        <div class="prog-bar">
                          <div class="prog-fill" [style.width.%]="prog.overallPct || 10"></div>
                        </div>
                        <span class="prog-meta">
                          Step {{ prog.step }}/{{ prog.maxStep }}
                          @if (prog.etaSec != null) { · ETA ~{{ prog.etaSec }}s }
                        </span>
                      } @else {
                        <span class="prog-meta">Waiting for GPU slot…</span>
                      }
                    </div>
                  </div>
                  <div class="mood-meta">
                    <div class="b-top">
                      @if (j.shotCode) { <span class="badge accent">{{ j.shotCode }}</span> }
                      <span class="muted">{{ j.templateName || j.templateKey || 'Workflow' }}</span>
                    </div>
                    <div class="clip-prompt" [title]="j.prompt || j.label || ''">{{ j.prompt || j.label || 'Generating take…' }}</div>
                  </div>
                </article>
              }

              @for (c of sortedFlatClips(); track c.id) {
                <article class="mood-card" [class.selected-card]="isSelected(c.id)" [attr.data-testid]="'sb-clip-' + c.id">
                  <div class="mood-media clickable" [class.contain-media]="shouldContain(c)" (click)="openTheatre.emit(c.id)">
                    @if (c.mediaType === 'Image') {
                      <img [src]="c.mediaUrl || c.videoUrl" [alt]="c.prompt" />
                    } @else {
                      <video [src]="c.videoUrl" [poster]="c.posterUrl" muted loop playsinline preload="metadata"></video>
                    }
                    @if (showSafeGuides()) {
                      <div class="safe-guides-overlay" data-testid="safe-guides-overlay"></div>
                    }
                    <button
                      type="button"
                      class="sel-check"
                      [class.checked]="isSelected(c.id)"
                      [attr.data-testid]="'sb-select-' + c.id"
                      aria-label="Select take"
                      (click)="toggleSelect(c.id, $event)">
                      {{ isSelected(c.id) ? '✓' : '' }}
                    </button>
                    <span class="badge status-tag" [class.ok]="c.status === 'Approved'">{{ c.status }}</span>
                    <span class="badge type-tag">
                      {{ c.templateKey === '__external-import' ? 'Imported ' : '' }}{{ c.mediaType === 'Image' ? 'Still' : 'Video' }}
                    </span>
                  </div>
                  <div class="mood-meta">
                    <div class="b-top">
                      @if (c.shotCode) { <span class="badge accent">{{ c.shotCode }}</span> }
                      <span class="muted">{{ c.width }}×{{ c.height }}</span>
                    </div>
                    <div class="clip-prompt" [title]="c.prompt">{{ c.prompt }}</div>
                    <div class="mood-btns">
                      <button type="button" class="btn sm" [class.primary]="c.status === 'Starred'" title="Star" (click)="setStatus(c, 'Starred')">★</button>
                      <button type="button" class="btn sm primary" (click)="setStatus(c, 'Approved')">✓ Approve</button>
                      @if (c.mediaType === 'Image') {
                        <button
                          type="button"
                          class="btn sm"
                          [attr.data-testid]="'sb-animate-' + c.id"
                          title="Promote still and animate with I2V"
                          (click)="animateStill.emit(c)">
                          Animate (I2V)
                        </button>
                      }
                      @if (sequences().length > 0) {
                        <select
                          class="input seq-quick-add"
                          aria-label="Add take to sequence"
                          [ngModel]="''"
                          (ngModelChange)="onQuickAddToSeq(c, $event)">
                          <option value="">+ Seq…</option>
                          @for (seq of sequences(); track seq.id) {
                            <option [value]="seq.id">{{ seq.title }}</option>
                          }
                        </select>
                      }
                    </div>
                  </div>
                </article>
              }
            </div>
          }
        </div>
      }

      @if (sceneAssets().length > 0) {
        <details class="assets-tray" data-testid="sb-assets-tray">
          <summary>Scene Assets ({{ sceneAssets().length }}) — Promoted stills & uploaded references</summary>
          <div class="assets-grid">
            @for (a of sceneAssets(); track a.id) {
              <div class="asset-pill">
                @if (a.thumbUrl) {
                  <img [src]="a.thumbUrl" [alt]="a.originalFileName" />
                }
                <div class="asset-info">
                  <strong>{{ a.label || a.originalFileName }}</strong>
                  <span class="muted">{{ a.mediaType }} @if (a.shotCode) { · {{ a.shotCode }} }</span>
                </div>
              </div>
            }
          </div>
        </details>
      }
    </section>
  `,
  styles: [`
    .head-row { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; margin-bottom: 12px; }
    .title-row { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; h3 { margin: 0; font-size: 15px; } }
    .pill-group, .view-toggle { display: flex; gap: 4px; flex-wrap: wrap; align-items: center; }
    .sm-aspect-sel { width: auto; padding: 3px 7px; font-size: 12px; }
    .shot-stack-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(var(--shot-min, 290px), 1fr));
      gap: 14px;
      align-items: start;
    }
    .shot-cell {
      display: flex; flex-direction: column; gap: 6px; min-width: 0;
      &.expanded { grid-column: 1 / -1; }
      &.is-stack .mood-card {
        box-shadow: 4px 4px 0 -1px var(--bg), 4px 4px 0 0 var(--border), 8px 8px 0 -1px var(--bg), 8px 8px 0 0 rgba(99, 102, 241, 0.45);
      }
    }
    .shot-cell-head { display: flex; justify-content: space-between; align-items: center; gap: 6px; flex-wrap: wrap; min-height: 26px; }
    .shot-single-slot { display: flex; flex-direction: column; }
    .stack-pill { font-size: 11px; padding: 2px 7px; }
    .shot-groups { display: flex; flex-direction: column; gap: 16px; }
    .shot-group { display: flex; flex-direction: column; gap: 8px; }
    .shot-group-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; padding-bottom: 4px; border-bottom: 1px solid var(--border); flex-wrap: wrap; }
    .lane-left, .lane-actions { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .mood-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(var(--grid-min, 240px), 1fr)); gap: 12px; margin-top: 8px; }
    .mood-card {
      border: 1px solid var(--border); border-radius: 8px; overflow: hidden; background: var(--bg); display: flex; flex-direction: column;
      &.selected-card { border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent); }
    }
    .sel-check {
      position: absolute; top: 6px; right: 6px; z-index: 3;
      width: 22px; height: 22px; border-radius: 6px; border: 1.5px solid rgba(255, 255, 255, 0.7);
      background: rgba(0, 0, 0, 0.55); color: #fff; font-size: 12px; font-weight: 700;
      cursor: pointer; display: grid; place-items: center; padding: 0;
      &.checked { background: var(--accent); border-color: var(--accent); }
    }
    .rendering-card { border-style: dashed; border-color: rgba(99, 102, 241, 0.65); }
    .mood-media {
      position: relative; aspect-ratio: var(--media-aspect, 16 / 9); background: #000;
      &.clickable { cursor: pointer; }
      img, video { width: 100%; height: 100%; object-fit: cover; display: block; }
    }
    .rendering-frame {
      background: repeating-linear-gradient(-45deg, rgba(99, 102, 241, 0.08), rgba(99, 102, 241, 0.08) 10px, rgba(0, 0, 0, 0.25) 10px, rgba(0, 0, 0, 0.25) 20px);
      display: flex; align-items: center; justify-content: center; padding: 12px;
    }
    .rendering-center { display: flex; flex-direction: column; align-items: center; gap: 8px; width: 100%; max-width: 190px; text-align: center; }
    .prog-bar { width: 100%; height: 6px; border-radius: 999px; background: rgba(255, 255, 255, 0.12); overflow: hidden; }
    .prog-fill { height: 100%; background: var(--accent); transition: width 0.2s ease; }
    .prog-meta { font-size: 11px; color: var(--muted); }
    .status-tag { position: absolute; top: 6px; left: 6px; }
    .type-tag { position: absolute; bottom: 6px; right: 6px; }
    .mood-meta { padding: 8px; display: flex; flex-direction: column; gap: 6px; }
    .b-top { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .clip-prompt { font-size: 12px; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .mood-btns { display: flex; gap: 5px; flex-wrap: wrap; align-items: center; }
    .seq-quick-add { width: auto; max-width: 96px; padding: 3px 6px; font-size: 11px; }
    .empty-takes { padding: 20px; text-align: center; border: 1px dashed var(--border); border-radius: 8px; }
    .assets-tray { margin-top: 14px; border-top: 1px solid var(--border); padding-top: 10px; summary { cursor: pointer; font-size: 12px; font-weight: 600; color: var(--muted); } }
    .assets-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); gap: 8px; margin-top: 8px; }
    .asset-pill {
      display: flex; gap: 8px; align-items: center; padding: 6px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg);
      img { width: 38px; height: 38px; object-fit: cover; border-radius: 4px; flex-shrink: 0; }
    }
    .asset-info { min-width: 0; display: flex; flex-direction: column; font-size: 12px; strong { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; } }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class SceneTakeBoardComponent {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);

  readonly sceneNumber = input<string>('SC01');
  readonly aspectProfile = input<string>('16:9');
  readonly clips = input<OutputClip[]>([]);
  readonly activeJobs = input<QueueJob[]>([]);
  readonly progressByJob = input<Record<string, JobProgressEvent>>({});
  readonly sceneAssets = input<Asset[]>([]);
  readonly sequences = input<FilmSequenceSummary[]>([]);

  readonly openTheatre = output<string>();
  readonly clipUpdated = output<OutputClip>();
  readonly batchChanged = output<void>();
  readonly compareTakes = output<OutputClip[]>();
  readonly cutSequenceWithIds = output<string[]>();
  readonly animateStill = output<OutputClip>();
  readonly sequenceUpdated = output<string>();

  readonly filter = signal<TakeFilter>('all');
  readonly viewMode = signal<ViewMode>('grouped');
  readonly sortOrder = signal<SortOrder>('story');
  readonly aspectOverride = signal<string>('');
  readonly showSafeGuides = signal(false);
  readonly selectedIds = signal<string[]>([]);
  readonly expandedShots = signal<Record<string, boolean>>({});
  private lastSelectedId: string | null = null;

  readonly normalizedBoardAspect = computed(() => normalizeAspectProfile(this.aspectProfile()));
  readonly effectiveAspect = computed(() =>
    normalizeAspectProfile(this.aspectOverride() || this.aspectProfile())
  );
  readonly gridMinCol = computed(() => gridMinColumnPx(this.effectiveAspect()));
  readonly shotStackMinCol = computed(() => {
    const a = this.effectiveAspect();
    if (a === '9:16') return 215;
    if (a === '1:1') return 240;
    return 290;
  });

  isShotExpanded(grp: ShotLaneGroup): boolean {
    if (grp.jobs.length > 0 && (grp.items.length > 0 || grp.jobs.length > 1)) return true;
    return !!this.expandedShots()[grp.shotCode];
  }

  toggleShotExpanded(shotCode: string): void {
    this.expandedShots.update(map => ({ ...map, [shotCode]: !map[shotCode] }));
  }

  heroTake(items: OutputClip[]): OutputClip | undefined {
    if (items.length === 0) return undefined;
    return (
      items.find(c => c.status === 'Approved') ??
      items.find(c => c.status === 'Starred') ??
      items[0]
    );
  }

  visibleShotItems(grp: ShotLaneGroup, expanded: boolean): OutputClip[] {
    if (expanded) return grp.items;
    const hero = this.heroTake(grp.items);
    return hero ? [hero] : [];
  }

  shouldContain(clip: OutputClip): boolean {
    return shouldContainInFrame(clip.width, clip.height, this.effectiveAspect());
  }

  jobProgress(jobId: string): JobProgressEvent | undefined {
    return this.progressByJob()[jobId];
  }

  jobStatusLabel(job: QueueJob): string {
    switch (job.state) {
      case 'Running': return '⟳ Rendering';
      case 'Submitted':
      case 'PreparingAssets': return '⟳ Starting';
      case 'Ingesting': return '⟳ Ingesting';
      default: return 'Queued';
    }
  }

  readonly visibleJobs = computed(() =>
    this.filter() === 'Approved' ? [] : this.activeJobs()
  );

  readonly stillCount = computed(() => this.clips().filter(c => c.mediaType === 'Image').length);
  readonly videoCount = computed(() => this.clips().filter(c => c.mediaType === 'Video').length);
  readonly approvedCount = computed(() => this.clips().filter(c => c.status === 'Approved').length);

  readonly filteredClips = computed(() => {
    const f = this.filter();
    const list = this.clips();
    if (f === 'all') return list;
    if (f === 'Approved') return list.filter(c => c.status === 'Approved');
    return list.filter(c => c.mediaType === f);
  });

  readonly sortedFlatClips = computed(() => {
    const list = [...this.filteredClips()];
    if (this.sortOrder() === 'newest') return list;
    return list.sort((a, b) => this.compareShotCodes(a.shotCode, b.shotCode));
  });

  readonly groupedClips = computed<ShotLaneGroup[]>(() => {
    const groups = new Map<string, ShotLaneGroup>();
    for (const j of this.visibleJobs()) {
      const code = j.shotCode?.trim() || 'Unassigned Shot';
      const entry = groups.get(code) ?? { shotCode: code, items: [], jobs: [] };
      entry.jobs.push(j);
      groups.set(code, entry);
    }
    for (const c of this.filteredClips()) {
      const code = c.shotCode?.trim() || 'Unassigned Shot';
      const entry = groups.get(code) ?? { shotCode: code, items: [], jobs: [] };
      entry.items.push(c);
      groups.set(code, entry);
    }
    const entries = Array.from(groups.values());
    if (this.sortOrder() === 'story') {
      entries.sort((a, b) => this.compareShotCodes(a.shotCode, b.shotCode));
    }
    return entries;
  });

  private compareShotCodes(a?: string | null, b?: string | null): number {
    const ca = a?.trim() || 'Unassigned Shot';
    const cb = b?.trim() || 'Unassigned Shot';
    const aUnassigned = ca === 'Unassigned Shot';
    const bUnassigned = cb === 'Unassigned Shot';
    if (aUnassigned && bUnassigned) return 0;
    if (aUnassigned) return 1;
    if (bUnassigned) return -1;
    return SHOT_COLLATOR.compare(ca, cb);
  }

  setStatus(clip: OutputClip, status: OutputClip['status']): void {
    // Use keepalive fetch so rapid page navigation immediately after clicking Approve never aborts the request
    if (typeof fetch === 'function') {
      fetch(`/api/clips/${clip.id}`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ status }),
        keepalive: true,
      })
        .then(async res => {
          if (!res.ok) throw new Error(`HTTP ${res.status}`);
          const updated = (await res.json()) as OutputClip;
          this.clipUpdated.emit(updated);
        })
        .catch(e => this.fb.error(this.fb.extractError(e, 'Failed to update clip status')));
      return;
    }
    this.api.patchClip(clip.id, { status }).subscribe({
      next: updated => this.clipUpdated.emit(updated),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to update clip status')),
    });
  }

  readonly visibleOrderedClipIds = computed(() => {
    if (this.viewMode() === 'grouped') {
      return this.groupedClips().flatMap(g => {
        if (this.isShotExpanded(g)) return g.items.map(c => c.id);
        const hero = this.heroTake(g.items);
        return hero ? [hero.id] : [];
      });
    }
    if (this.viewMode() === 'lanes') {
      return this.groupedClips().flatMap(g => g.items.map(c => c.id));
    }
    return this.sortedFlatClips().map(c => c.id);
  });

  readonly allVisibleSelected = computed(() => {
    const vis = this.visibleOrderedClipIds();
    const sel = new Set(this.selectedIds());
    return vis.length > 0 && vis.every(id => sel.has(id));
  });

  isSelected(id: string): boolean {
    return this.selectedIds().includes(id);
  }

  toggleSelect(id: string, ev: MouseEvent): void {
    ev.stopPropagation();
    const ordered = this.visibleOrderedClipIds();
    const cur = new Set(this.selectedIds());

    if (ev.shiftKey && this.lastSelectedId && ordered.includes(this.lastSelectedId)) {
      const a = ordered.indexOf(this.lastSelectedId);
      const b = ordered.indexOf(id);
      const [lo, hi] = a < b ? [a, b] : [b, a];
      for (let i = lo; i <= hi; i++) cur.add(ordered[i]);
    } else if (cur.has(id)) {
      cur.delete(id);
    } else {
      cur.add(id);
    }
    this.lastSelectedId = id;
    this.selectedIds.set(ordered.filter(x => cur.has(x)));
  }

  toggleSelectAllVisible(): void {
    if (this.allVisibleSelected()) {
      this.selectedIds.set([]);
    } else {
      this.selectedIds.set(this.visibleOrderedClipIds());
    }
  }

  approveAllInLane(items: OutputClip[]): void {
    const ids = items.map(c => c.id);
    if (ids.length === 0) return;
    this.api.batchPatchClips({ ids, status: 'Approved' }).subscribe({
      next: res => {
        this.fb.ok(`Approved ${res.updated} take(s) in shot`);
        this.batchChanged.emit();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to approve shot takes')),
    });
  }

  applyBulkStatus(status: 'Approved' | 'Starred' | 'Archived'): void {
    const ids = this.selectedIds();
    if (ids.length === 0) return;
    this.api.batchPatchClips({ ids, status }).subscribe({
      next: res => {
        this.fb.ok(`Updated ${res.updated} take(s) → ${status}`);
        this.selectedIds.set([]);
        this.batchChanged.emit();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Bulk status update failed')),
    });
  }

  applyBulkAutoNumber(): void {
    const ids = this.selectedIds();
    if (ids.length === 0) return;
    this.api.batchPatchClips({
      ids,
      autoNumberPrefix: this.sceneNumber(),
      autoNumberStart: 10,
      autoNumberStep: 10,
    }).subscribe({
      next: res => {
        this.fb.ok(`Auto-numbered ${res.updated} take(s) (${this.sceneNumber()}_010, +10)`);
        this.selectedIds.set([]);
        this.batchChanged.emit();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Auto-numbering failed')),
    });
  }

  openBulkCompare(): void {
    const sel = new Set(this.selectedIds());
    const chosen = this.clips().filter(c => sel.has(c.id));
    if (chosen.length >= 2) this.compareTakes.emit(chosen);
  }

  onQuickAddToSeq(clip: OutputClip, seqId: string): void {
    if (!seqId) return;
    this.api.getFilmSequence(seqId).subscribe({
      next: seq => {
        const isStill = clip.mediaType === 'Image';
        const dur = isStill ? 2.0 : Math.max(0.5, Math.round((clip.durationMs / 1000) * 1000) / 1000);
        const existingShots = seq.shots.map(s => ({
          outputClipId: s.outputClipId,
          shotCode: s.shotCode ?? null,
          directorNote: s.directorNote ?? null,
          trimStartSec: s.trimStartSec,
          trimEndSec: s.trimEndSec,
          holdDurationSec: s.holdDurationSec,
        }));
        const appended = {
          outputClipId: clip.id,
          shotCode: clip.shotCode ?? `Shot_${String(existingShots.length + 1).padStart(3, '0')}`,
          directorNote: clip.visualCueSummary ?? null,
          trimStartSec: 0,
          trimEndSec: isStill ? 0 : dur,
          holdDurationSec: isStill ? 2.0 : dur,
        };
        this.api.updateFilmSequence(seq.id, {
          outputProfile: seq.outputProfile,
          scaleMode: seq.scaleMode,
          burnInSlate: seq.burnInSlate,
          preferUpscaled: seq.preferUpscaled,
          shots: [...existingShots, appended],
        }).subscribe({
          next: () => {
            this.fb.ok(`Added take to sequence "${seq.title}"`);
            this.sequenceUpdated.emit(seq.id);
          },
          error: e => this.fb.error(this.fb.extractError(e, 'Failed to append shot to sequence')),
        });
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to load sequence')),
    });
  }
}
