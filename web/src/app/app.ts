import { ChangeDetectionStrategy, Component, OnInit, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { StudioApiService } from './core/studio-api.service';
import { StudioRealtimeService } from './core/studio-realtime.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="shell">
      <header class="topbar">
        <div class="brand">
          <span class="logo">◆</span>
          <span>ComfyOrchestrator</span>
          <span class="badge">{{ status().mode }}</span>
        </div>

        <nav class="nav" aria-label="Primary">
          <a routerLink="/compose" routerLinkActive="active">Compose</a>
          <a routerLink="/queue" routerLinkActive="active">Queue</a>
          <a routerLink="/gallery" routerLinkActive="active">Gallery</a>
          <a routerLink="/library" routerLinkActive="active">Library</a>
          <a routerLink="/templates" routerLinkActive="active">Templates</a>
          <span class="nav-sep" aria-hidden="true"></span>
          <a routerLink="/material-kits" routerLinkActive="active">Material Kits</a>
          <a routerLink="/reels" routerLinkActive="active">Reels</a>
          <span class="nav-sep" aria-hidden="true"></span>
          <a routerLink="/scene-boards" routerLinkActive="active">Scene Boards</a>
          <a routerLink="/sequences" routerLinkActive="active">Sequences</a>
        </nav>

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
              <button type="button" class="btn sm" (click)="rt.dismissAlert(al.seq)">×</button>
            </div>
          }
        </div>
      }

      <main class="content">
        <router-outlet />
      </main>
    </div>
  `,
  styles: [`
    .shell { display: flex; flex-direction: column; min-height: 100vh; }
    .topbar {
      display: flex; align-items: center; justify-content: space-between; gap: 16px;
      padding: 10px 18px; background: var(--surface); border-bottom: 1px solid var(--border);
      position: sticky; top: 0; z-index: 40; flex-wrap: wrap;
    }
    .brand { display: flex; align-items: center; gap: 8px; font-weight: 700; font-size: 15px; }
    .logo { color: var(--accent); }
    .nav { display: flex; gap: 6px; align-items: center; flex-wrap: wrap; }
    .nav-sep { width: 1px; height: 18px; background: var(--border); margin: 0 4px; }
    .nav a {
      text-decoration: none; color: var(--muted); padding: 6px 12px; border-radius: 8px; font-weight: 500;
      &:hover { color: var(--text); background: var(--surface-2); }
      &.active { color: #fff; background: var(--accent); }
    }
    .server-pill { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .meta { color: var(--muted); font-size: 12px; }
    .alerts { display: flex; flex-direction: column; gap: 6px; padding: 8px 18px 0; }
    .alert-item {
      display: flex; align-items: center; justify-content: space-between; gap: 12px;
      padding: 8px 12px; border-radius: 8px; border: 1px solid var(--border); background: var(--surface-2);
      &.warn { border-color: rgba(245, 158, 11, 0.5); color: #fde68a; }
      &.err { border-color: rgba(239, 68, 68, 0.5); color: #fecaca; }
    }
    .content { flex: 1; padding: 18px; max-width: 1520px; width: 100%; margin: 0 auto; }
  `],
})
export class App implements OnInit {
  protected readonly rt = inject(StudioRealtimeService);
  private readonly api = inject(StudioApiService);

  readonly status = this.rt.serverStatus;
  readonly vramText = computed(() => {
    const s = this.status();
    if (!s.vramTotal || s.vramFree == null) return '';
    const gb = 1024 * 1024 * 1024;
    return `${(s.vramFree / gb).toFixed(1)}/${(s.vramTotal / gb).toFixed(0)} GB free`;
  });

  ngOnInit(): void {
    this.rt.start();
  }

  freeVram(): void {
    this.api.freeVram().subscribe();
  }
}
