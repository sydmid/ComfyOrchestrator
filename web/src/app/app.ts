import { ChangeDetectionStrategy, Component, HostListener, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Subscription, filter } from 'rxjs';
import { formatEta } from './core/format-eta';
import { StudioApiService } from './core/studio-api.service';
import { StudioFeedbackService } from './core/studio-feedback.service';
import { StudioRealtimeService } from './core/studio-realtime.service';
import { TaxonomyStoreService } from './core/taxonomy-store.service';
import { QueueHealthBannerComponent } from './shared/queue-health-banner.component';

type WorkspaceKey = 'studio' | 'reels' | 'film';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, QueueHealthBannerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="shell">
      <header class="topbar">
        <div class="brand-group">
          <div class="brand">
            <span class="logo">◆</span>
            <span class="brand-name">ComfyOrchestrator</span>
          </div>

          <button
            type="button"
            class="btn sm mobile-menu-btn"
            data-testid="mobile-nav-toggle"
            aria-label="Toggle navigation menu"
            [attr.aria-expanded]="mobileMenuOpen()"
            (click)="mobileMenuOpen.set(!mobileMenuOpen())">
            ☰
          </button>
        </div>

        <nav class="nav-cluster" [class.open]="mobileMenuOpen()" aria-label="Primary">
          <div class="workspace-stack">
            <div class="ws-switcher" role="group" aria-label="Workspace">
              <button
                type="button"
                class="ws-tab"
                data-testid="ws-studio"
                [class.active]="activeWorkspace() === 'studio'"
                (click)="switchWorkspace('studio')">
                Studio
              </button>
              <button
                type="button"
                class="ws-tab"
                data-testid="ws-reels"
                [class.active]="activeWorkspace() === 'reels'"
                (click)="switchWorkspace('reels')">
                Reel Factory
              </button>
              <button
                type="button"
                class="ws-tab"
                data-testid="ws-film"
                [class.active]="activeWorkspace() === 'film'"
                (click)="switchWorkspace('film')">
                Film Studio
              </button>
            </div>

            <div class="sub-nav">
              @if (activeWorkspace() === 'studio') {
                <a routerLink="/compose" routerLinkActive="active" (click)="closeMobileNav()">Compose</a>
                <a routerLink="/library" routerLinkActive="active" (click)="closeMobileNav()">Library</a>
                <a routerLink="/node-editor" routerLinkActive="active" (click)="closeMobileNav()">Pipelines</a>
                <a routerLink="/templates" routerLinkActive="active" (click)="closeMobileNav()">Templates</a>
                <a routerLink="/taxonomies" routerLinkActive="active" (click)="closeMobileNav()">Taxonomies</a>
              } @else if (activeWorkspace() === 'reels') {
                <a routerLink="/material-kits" routerLinkActive="active" (click)="closeMobileNav()">Material Kits</a>
                <a routerLink="/reels" routerLinkActive="active" (click)="closeMobileNav()">Reels</a>
              } @else {
                <a routerLink="/scene-boards" routerLinkActive="active" (click)="closeMobileNav()">Scene Boards</a>
                <a routerLink="/sequences" routerLinkActive="active" (click)="closeMobileNav()">Sequences</a>
              }
            </div>
          </div>

          <div class="pinned-nav">
            <a routerLink="/gallery" routerLinkActive="active" class="pinned-link" (click)="closeMobileNav()">Gallery</a>
            <a routerLink="/queue" routerLinkActive="active" class="pinned-link" (click)="closeMobileNav()">Queue</a>
          </div>
        </nav>

        <div class="server-pill">
          @if (activeProgress(); as prog) {
            <a
              routerLink="/queue"
              class="badge accent job-pill"
              data-testid="topbar-job-pill"
              title="View active job in Queue">
              Running · {{ prog.overallPct }}%@if (prog.etaSec !== null && prog.etaSec !== undefined) { · ETA {{ formatEta(prog.etaSec) }} }
            </a>
          }
          @if (status().queuePaused) {
            <span class="badge warn">Paused</span>
          }
          <div class="conn-wrap" data-testid="server-badge">
            <button
              type="button"
              class="conn-btn"
              [class.ok]="status().state === 'Connected'"
              [class.warn]="status().state === 'Degraded' || status().state === 'Unknown'"
              [class.err]="status().state === 'Disconnected'"
              [attr.aria-label]="'ComfyUI server: ' + status().state"
              aria-haspopup="true">
              @if (status().state === 'Connected') {
                <svg viewBox="0 0 16 16" width="13" height="13" fill="none" aria-hidden="true">
                  <circle cx="8" cy="8" r="3.5" fill="currentColor" />
                  <circle cx="8" cy="8" r="6.25" stroke="currentColor" stroke-opacity="0.35" stroke-width="1.2" />
                </svg>
              } @else if (status().state === 'Disconnected') {
                <svg viewBox="0 0 16 16" width="13" height="13" fill="none" aria-hidden="true">
                  <path d="M5.2 5.2L10.8 10.8M10.8 5.2L5.2 10.8" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" />
                </svg>
              } @else {
                <svg viewBox="0 0 16 16" width="13" height="13" fill="none" aria-hidden="true">
                  <circle cx="8" cy="8" r="3.5" fill="currentColor" />
                  <circle cx="8" cy="8" r="6.25" stroke="currentColor" stroke-dasharray="2.5 2.5" stroke-width="1.2" />
                </svg>
              }
            </button>

            <div class="conn-popover-wrap" role="region" aria-label="Server and VRAM status">
              <div class="conn-popover">
                <div class="conn-row">
                  <span class="conn-state">
                    <span
                      class="conn-dot"
                      [class.ok]="status().state === 'Connected'"
                      [class.warn]="status().state === 'Degraded' || status().state === 'Unknown'"
                      [class.err]="status().state === 'Disconnected'"></span>
                    {{ status().state }}
                  </span>
                  <span class="conn-meta">{{ status().mode }}@if (status().latencyMs !== null && status().latencyMs !== undefined) { · {{ status().latencyMs }}ms }</span>
                </div>

                <div class="vram-box">
                  <div class="vram-head">
                    <span class="vram-label">VRAM</span>
                    <span class="vram-val">{{ vramText() || 'Unavailable' }}</span>
                  </div>
                  @if (vramUsedPct() !== null) {
                    <div class="vram-bar">
                      <div class="vram-fill" [style.width.%]="vramUsedPct()"></div>
                    </div>
                  }
                </div>

                <button type="button" class="btn sm vram-free-btn" (click)="freeVram()" title="Unload models & free VRAM">
                  Free VRAM
                </button>
              </div>
            </div>
          </div>
        </div>
      </header>

      <app-queue-health-banner />

      @if (rt.alerts().length > 0) {
        <div class="alerts" role="status" aria-live="polite">
          @for (al of rt.alerts(); track al.seq) {
            <div class="alert-item" [class.err]="al.level === 'error'" [class.warn]="al.level === 'warning'">
              <strong>[{{ al.code }}]</strong> {{ al.message }}
              <button type="button" class="btn sm" aria-label="Dismiss alert" (click)="rt.dismissAlert(al.seq)">×</button>
            </div>
          }
        </div>
      }

      <main class="content">
        <router-outlet />
      </main>

      @if (fb.toasts().length > 0) {
        <div class="toast-stack" role="status" aria-live="polite" data-testid="toast-stack">
          @for (t of fb.toasts(); track t.id) {
            <div class="toast-item" [class.ok]="t.level === 'ok'" [class.warn]="t.level === 'warn'" [class.err]="t.level === 'err'">
              <span class="toast-msg">{{ t.message }}</span>
              <div class="toast-actions">
                @if (t.onUndo) {
                  <button type="button" class="btn sm primary" data-testid="toast-undo-btn" (click)="fb.triggerUndo(t.id)">{{ t.undoLabel || 'Undo' }}</button>
                }
                <button type="button" class="btn sm" aria-label="Dismiss notification" (click)="fb.dismissToast(t.id)">×</button>
              </div>
            </div>
          }
        </div>
      }

      @if (fb.confirmState(); as c) {
        <div class="confirm-backdrop" (click)="fb.resolveConfirm(false)">
          <div class="card confirm-dialog" role="alertdialog" aria-modal="true" aria-labelledby="confirm-title" data-testid="confirm-dialog" (click)="$event.stopPropagation()">
            <h3 id="confirm-title">{{ c.title }}</h3>
            <p class="confirm-msg">{{ c.message }}</p>
            <div class="confirm-actions">
              <button type="button" class="btn sm" data-testid="confirm-dialog-cancel" (click)="fb.resolveConfirm(false)">{{ c.cancelLabel || 'Cancel' }}</button>
              <button type="button" class="btn sm" [class.danger]="c.danger" [class.primary]="!c.danger" data-testid="confirm-dialog-confirm" (click)="fb.resolveConfirm(true)">{{ c.confirmLabel || 'Confirm' }}</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .shell { display: flex; flex-direction: column; min-height: 100vh; }
    .topbar {
      display: flex; align-items: center; justify-content: space-between; gap: 14px;
      padding: 6px 16px; background: var(--surface); border-bottom: 1px solid var(--border);
      position: sticky; top: 0; z-index: 40; min-height: 56px;
    }
    .brand-group { display: flex; align-items: center; gap: 8px; flex-shrink: 0; }
    .brand { display: flex; align-items: center; gap: 8px; font-weight: 700; font-size: 14px; white-space: nowrap; letter-spacing: -0.01em; }
    .logo { color: var(--accent); }
    .mobile-menu-btn { display: none; }
    .nav-cluster {
      display: flex; align-items: center; justify-content: space-between;
      flex: 1; gap: 12px; min-width: 0;
    }
    .workspace-stack {
      display: flex; flex-direction: column; align-items: center; gap: 3px;
      margin: 0 auto;
    }
    .ws-switcher {
      display: inline-flex; align-items: center; gap: 2px; flex-shrink: 0;
    }
    .ws-tab {
      position: relative; border: 0; background: transparent; color: var(--muted);
      padding: 3px 10px; border-radius: 6px; font-size: 11.5px; font-weight: 600;
      letter-spacing: 0.01em; white-space: nowrap; transition: color 0.15s, background 0.15s;
      &:hover { color: var(--text); background: rgba(255, 255, 255, 0.04); }
      &.active {
        color: var(--text);
        background: rgba(255, 255, 255, 0.07);
      }
      &.active::after {
        content: ''; position: absolute; left: 22%; right: 22%; bottom: -1px;
        height: 1.5px; border-radius: 2px; background: var(--accent);
      }
    }
    .sub-nav {
      display: flex; align-items: center; justify-content: center; gap: 2px;
      padding-top: 2px; border-top: 1px solid rgba(255, 255, 255, 0.06);
    }
    .sub-nav a {
      text-decoration: none; color: var(--muted); padding: 2px 9px; border-radius: 5px;
      font-weight: 500; font-size: 12px; white-space: nowrap; transition: color 0.15s, background 0.15s;
      &:hover { color: var(--text); background: rgba(255, 255, 255, 0.05); }
      &.active {
        color: #e4dcff; background: rgba(124, 92, 255, 0.18);
        box-shadow: inset 0 0 0 1px rgba(124, 92, 255, 0.35);
      }
    }
    .pinned-nav {
      display: flex; align-items: center; gap: 4px; flex-shrink: 0;
      padding-right: 8px; border-right: 1px solid var(--border);
    }
    .pinned-link {
      text-decoration: none; color: var(--muted); padding: 5px 10px; border-radius: 7px;
      font-weight: 500; font-size: 12.5px; white-space: nowrap; transition: color 0.15s, background 0.15s;
      &:hover { color: var(--text); background: var(--surface-2); }
      &.active { color: #fff; background: var(--accent); }
    }
    .server-pill { display: flex; align-items: center; gap: 8px; flex-shrink: 0; }
    .conn-wrap { position: relative; display: inline-flex; align-items: center; }
    .conn-btn {
      width: 28px; height: 28px; border-radius: 8px; display: grid; place-items: center;
      border: 1px solid var(--border); background: var(--surface-2); padding: 0;
      transition: border-color 0.15s, background 0.15s, transform 0.15s;
      &.ok { color: var(--ok); border-color: rgba(34, 197, 94, 0.35); background: rgba(34, 197, 94, 0.08); }
      &.warn { color: var(--warn); border-color: rgba(245, 158, 11, 0.35); background: rgba(245, 158, 11, 0.08); }
      &.err { color: var(--err); border-color: rgba(239, 68, 68, 0.35); background: rgba(239, 68, 68, 0.08); }
      &:hover { transform: translateY(-0.5px); }
    }
    .conn-popover-wrap {
      position: absolute; top: 100%; right: 0; padding-top: 6px; z-index: 60;
      opacity: 0; visibility: hidden; pointer-events: none;
      transform: translateY(-4px); transition: opacity 0.15s ease, transform 0.15s ease, visibility 0.15s;
    }
    .conn-wrap:hover .conn-popover-wrap,
    .conn-wrap:focus-within .conn-popover-wrap {
      opacity: 1; visibility: visible; pointer-events: auto; transform: translateY(0);
    }
    .conn-popover {
      width: 230px; padding: 10px 12px; border-radius: 10px;
      background: var(--surface); border: 1px solid var(--border);
      box-shadow: 0 12px 28px rgba(0, 0, 0, 0.55);
      display: flex; flex-direction: column; gap: 9px;
    }
    .conn-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; font-size: 12px; }
    .conn-state { display: inline-flex; align-items: center; gap: 6px; font-weight: 600; color: var(--text); }
    .conn-dot {
      width: 7px; height: 7px; border-radius: 50%; background: var(--muted);
      &.ok { background: var(--ok); box-shadow: 0 0 6px rgba(34, 197, 94, 0.6); }
      &.warn { background: var(--warn); }
      &.err { background: var(--err); }
    }
    .conn-meta { color: var(--muted); font-size: 11px; }
    .vram-box { display: flex; flex-direction: column; gap: 5px; }
    .vram-head { display: flex; align-items: center; justify-content: space-between; font-size: 11.5px; }
    .vram-label { color: var(--muted); font-weight: 600; }
    .vram-val { color: var(--text); font-variant-numeric: tabular-nums; }
    .vram-bar { height: 4px; border-radius: 999px; background: var(--bg); overflow: hidden; border: 1px solid var(--border); }
    .vram-fill { height: 100%; background: linear-gradient(90deg, var(--accent), var(--cyan)); border-radius: 999px; }
    .vram-free-btn { width: 100%; justify-content: center; }
    @media (max-width: 1040px) {
      .topbar { padding: 6px 10px; gap: 8px; }
    }
    @media (max-width: 960px) {
      .topbar { flex-wrap: wrap; }
      .mobile-menu-btn { display: inline-flex; }
      .nav-cluster {
        display: none; width: 100%; flex: none; flex-direction: column; align-items: flex-start;
        padding-top: 8px; border-top: 1px solid var(--border); gap: 8px;
        &.open { display: flex; }
      }
      .workspace-stack { margin: 0; align-items: flex-start; }
      .sub-nav { justify-content: flex-start; flex-wrap: wrap; }
      .pinned-nav { padding-right: 0; border-right: 0; padding-top: 6px; border-top: 1px solid var(--border); width: 100%; }
    }
    .content { flex: 1; padding: 18px; max-width: 1520px; width: 100%; margin: 0 auto; }
    .job-pill { text-decoration: none; }
  `],
})
export class App implements OnInit, OnDestroy {
  protected readonly rt = inject(StudioRealtimeService);
  protected readonly fb = inject(StudioFeedbackService);
  private readonly api = inject(StudioApiService);
  private readonly taxonomies = inject(TaxonomyStoreService);
  private readonly router = inject(Router);
  private navSub?: Subscription;

  readonly activeWorkspace = signal<WorkspaceKey>('studio');
  readonly mobileMenuOpen = signal(false);
  readonly status = this.rt.serverStatus;
  readonly activeProgress = computed(() => {
    const entries = Object.values(this.rt.progressByJob());
    return entries.length > 0 ? entries[0] : null;
  });
  readonly vramText = computed(() => {
    const s = this.status();
    if (!s.vramTotal || s.vramFree == null) return '';
    const gb = 1024 * 1024 * 1024;
    return `${(s.vramFree / gb).toFixed(1)}/${(s.vramTotal / gb).toFixed(0)} GB free`;
  });
  readonly vramUsedPct = computed(() => {
    const s = this.status();
    if (!s.vramTotal || s.vramFree == null || s.vramTotal <= 0) return null;
    const used = Math.max(0, s.vramTotal - s.vramFree);
    return Math.min(100, Math.round((used / s.vramTotal) * 100));
  });

  ngOnInit(): void {
    this.rt.start();
    void this.taxonomies.loadAll();
    this.syncWorkspaceFromUrl(this.router.url);
    this.navSub = this.router.events
      .pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd))
      .subscribe(e => this.syncWorkspaceFromUrl(e.urlAfterRedirects));
  }

  ngOnDestroy(): void {
    this.navSub?.unsubscribe();
  }

  private syncWorkspaceFromUrl(url: string): void {
    const [path, query = ''] = url.split('?');
    if (path.startsWith('/node-editor')) {
      const scope = new URLSearchParams(query).get('scope')?.toLowerCase();
      if (scope === 'film') {
        this.activeWorkspace.set('film');
      } else if (scope === 'reels') {
        this.activeWorkspace.set('reels');
      } else {
        this.activeWorkspace.set('studio');
      }
      return;
    }

    if (path.startsWith('/material-kits') || path.startsWith('/reels')) {
      this.activeWorkspace.set('reels');
    } else if (path.startsWith('/scene-boards') || path.startsWith('/sequences')) {
      this.activeWorkspace.set('film');
    } else if (path.startsWith('/compose') || path.startsWith('/library') || path.startsWith('/templates') || path.startsWith('/taxonomies')) {
      this.activeWorkspace.set('studio');
    }
  }

  switchWorkspace(ws: WorkspaceKey): void {
    this.activeWorkspace.set(ws);
    this.mobileMenuOpen.set(false);
    const target = ws === 'reels' ? '/material-kits' : ws === 'film' ? '/scene-boards' : '/compose';
    this.router.navigate([target]);
  }

  closeMobileNav(): void {
    this.mobileMenuOpen.set(false);
  }

  formatEta(sec: number): string {
    return formatEta(sec);
  }

  freeVram(): void {
    this.api.freeVram().subscribe({
      next: () => this.fb.ok('Requested VRAM unload on ComfyUI server'),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to free VRAM')),
    });
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    if (this.fb.confirmState()) this.fb.resolveConfirm(false);
  }
}
