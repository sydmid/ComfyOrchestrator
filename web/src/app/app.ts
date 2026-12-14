import { ChangeDetectionStrategy, Component, HostListener, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Subscription, filter } from 'rxjs';
import { StudioApiService } from './core/studio-api.service';
import { StudioFeedbackService } from './core/studio-feedback.service';
import { StudioRealtimeService } from './core/studio-realtime.service';

type WorkspaceKey = 'studio' | 'reels' | 'film';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="shell">
      <header class="topbar">
        <div class="brand-group">
          <div class="brand">
            <span class="logo">◆</span>
            <span class="brand-name">ComfyOrchestrator</span>
            <span class="badge">{{ status().mode }}</span>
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

        <div class="nav-cluster" [class.open]="mobileMenuOpen()">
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

          <nav class="nav" aria-label="Primary">
            @if (activeWorkspace() === 'studio') {
              <a routerLink="/compose" routerLinkActive="active" (click)="closeMobileNav()">Compose</a>
              <a routerLink="/library" routerLinkActive="active" (click)="closeMobileNav()">Library</a>
              <a routerLink="/templates" routerLinkActive="active" (click)="closeMobileNav()">Templates</a>
            } @else if (activeWorkspace() === 'reels') {
              <a routerLink="/material-kits" routerLinkActive="active" (click)="closeMobileNav()">Material Kits</a>
              <a routerLink="/reels" routerLinkActive="active" (click)="closeMobileNav()">Reels</a>
            } @else {
              <a routerLink="/scene-boards" routerLinkActive="active" (click)="closeMobileNav()">Scene Boards</a>
              <a routerLink="/sequences" routerLinkActive="active" (click)="closeMobileNav()">Sequences</a>
            }
            <span class="nav-sep" aria-hidden="true"></span>
            <a routerLink="/gallery" routerLinkActive="active" class="pinned-link" (click)="closeMobileNav()">Gallery</a>
            <a routerLink="/queue" routerLinkActive="active" class="pinned-link" (click)="closeMobileNav()">Queue</a>
          </nav>
        </div>

        <div class="server-pill" data-testid="server-badge">
          <span
            class="badge"
            [class.ok]="status().state === 'Connected'"
            [class.warn]="status().state === 'Degraded' || status().state === 'Unknown'"
            [class.err]="status().state === 'Disconnected'">
            ● {{ status().state }}
          </span>
          @if (status().latencyMs !== null && status().latencyMs !== undefined) {
            <span class="meta">{{ status().latencyMs }}ms</span>
          }
          @if (vramText()) {
            <span class="meta">{{ vramText() }}</span>
          }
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
          <button type="button" class="btn sm" (click)="freeVram()" title="Unload models & free VRAM">Free VRAM</button>
        </div>
      </header>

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
      display: flex; align-items: center; justify-content: space-between; gap: 12px;
      padding: 8px 16px; background: var(--surface); border-bottom: 1px solid var(--border);
      position: sticky; top: 0; z-index: 40; min-height: 54px;
    }
    .brand-group { display: flex; align-items: center; gap: 8px; flex-shrink: 0; }
    .brand { display: flex; align-items: center; gap: 8px; font-weight: 700; font-size: 14px; white-space: nowrap; }
    .logo { color: var(--accent); }
    .mobile-menu-btn { display: none; }
    .nav-cluster { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .ws-switcher {
      display: inline-flex; background: var(--bg); border: 1px solid var(--border);
      border-radius: 8px; padding: 2px; gap: 2px; flex-shrink: 0;
    }
    .ws-tab {
      border: 0; background: transparent; color: var(--muted); padding: 4px 9px;
      border-radius: 6px; font-size: 12px; font-weight: 600; white-space: nowrap;
      &:hover { color: var(--text); }
      &.active { background: var(--surface-2); color: var(--text); box-shadow: inset 0 0 0 1px var(--border); }
    }
    .nav { display: flex; gap: 4px; align-items: center; flex-wrap: nowrap; }
    .nav-sep { width: 1px; height: 18px; background: var(--border); margin: 0 4px; flex-shrink: 0; }
    .nav a {
      text-decoration: none; color: var(--muted); padding: 5px 9px; border-radius: 7px; font-weight: 500;
      font-size: 13px; white-space: nowrap;
      &:hover { color: var(--text); background: var(--surface-2); }
      &.active { color: #fff; background: var(--accent); }
    }
    .server-pill { display: flex; align-items: center; gap: 8px; flex-shrink: 0; }
    @media (max-width: 1140px) {
      .topbar { padding: 8px 10px; gap: 8px; }
      .brand-name { display: none; }
      .server-pill .meta:first-of-type { display: none; }
    }
    @media (max-width: 960px) {
      .topbar { flex-wrap: wrap; }
      .mobile-menu-btn { display: inline-flex; }
      .nav-cluster {
        display: none; width: 100%; flex-direction: column; align-items: flex-start;
        padding-top: 8px; border-top: 1px solid var(--border);
        &.open { display: flex; }
      }
      .nav { flex-wrap: wrap; }
    }
    .meta { color: var(--muted); font-size: 12px; }
    .alerts { display: flex; flex-direction: column; gap: 6px; padding: 8px 18px 0; }
    .alert-item {
      display: flex; align-items: center; justify-content: space-between; gap: 12px;
      padding: 8px 12px; border-radius: 8px; border: 1px solid var(--border); background: var(--surface-2);
      &.warn { border-color: rgba(245, 158, 11, 0.5); color: #fde68a; }
      &.err { border-color: rgba(239, 68, 68, 0.5); color: #fecaca; }
    }
    .content { flex: 1; padding: 18px; max-width: 1520px; width: 100%; margin: 0 auto; }
    .job-pill { text-decoration: none; }
    .toast-stack {
      position: fixed; bottom: 18px; right: 18px; z-index: 120;
      display: flex; flex-direction: column; gap: 8px; max-width: 420px;
    }
    .toast-item {
      display: flex; align-items: center; justify-content: space-between; gap: 10px;
      padding: 10px 12px; border-radius: 8px; background: var(--surface); border: 1px solid var(--border);
      box-shadow: 0 8px 24px rgba(0, 0, 0, 0.45); font-size: 13px;
      &.ok { border-color: rgba(34, 197, 94, 0.55); color: #86efac; }
      &.warn { border-color: rgba(245, 158, 11, 0.55); color: #fcd34d; }
      &.err { border-color: rgba(239, 68, 68, 0.55); color: #fecaca; }
    }
    .toast-actions { display: flex; gap: 6px; flex-shrink: 0; }
    .confirm-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.72); z-index: 130;
      display: grid; place-items: center; padding: 16px;
    }
    .confirm-dialog { width: min(440px, 100%); display: flex; flex-direction: column; gap: 12px; }
    .confirm-dialog h3 { margin: 0; font-size: 16px; }
    .confirm-msg { margin: 0; color: var(--muted); font-size: 13px; }
    .confirm-actions { display: flex; justify-content: flex-end; gap: 8px; }
  `],
})
export class App implements OnInit, OnDestroy {
  protected readonly rt = inject(StudioRealtimeService);
  protected readonly fb = inject(StudioFeedbackService);
  private readonly api = inject(StudioApiService);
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

  ngOnInit(): void {
    this.rt.start();
    this.syncWorkspaceFromUrl(this.router.url);
    this.navSub = this.router.events
      .pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd))
      .subscribe(e => this.syncWorkspaceFromUrl(e.urlAfterRedirects));
  }

  ngOnDestroy(): void {
    this.navSub?.unsubscribe();
  }

  private syncWorkspaceFromUrl(url: string): void {
    if (url.startsWith('/material-kits') || url.startsWith('/reels')) {
      this.activeWorkspace.set('reels');
    } else if (url.startsWith('/scene-boards') || url.startsWith('/sequences')) {
      this.activeWorkspace.set('film');
    } else if (url.startsWith('/compose') || url.startsWith('/library') || url.startsWith('/templates')) {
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
    const s = Math.max(0, Math.round(sec));
    const m = Math.floor(s / 60);
    const rem = s % 60;
    return m > 0 ? `${m}m ${rem}s` : `${rem}s`;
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
