import { Injectable, signal } from '@angular/core';

export interface ToastItem {
  id: number;
  level: 'ok' | 'err' | 'warn' | 'info';
  message: string;
  undoLabel?: string;
  onUndo?: () => void;
}

export interface ConfirmOptions {
  title: string;
  message: string;
  confirmLabel?: string;
  cancelLabel?: string;
  danger?: boolean;
}

interface ConfirmState extends ConfirmOptions {
  resolve: (ok: boolean) => void;
}

@Injectable({ providedIn: 'root' })
export class StudioFeedbackService {
  private nextId = 1;
  private timers = new Map<number, ReturnType<typeof setTimeout>>();

  readonly toasts = signal<ToastItem[]>([]);
  readonly confirmState = signal<ConfirmState | null>(null);

  showToast(
    message: string,
    level: ToastItem['level'] = 'info',
    opts?: { durationMs?: number; undoLabel?: string; onUndo?: () => void }
  ): number {
    const id = this.nextId++;
    const item: ToastItem = {
      id,
      level,
      message,
      undoLabel: opts?.undoLabel,
      onUndo: opts?.onUndo,
    };
    this.toasts.update(list => [item, ...list].slice(0, 5));

    const duration = opts?.durationMs ?? (opts?.onUndo ? 5000 : 4000);
    if (duration > 0) {
      const t = setTimeout(() => this.dismissToast(id), duration);
      this.timers.set(id, t);
    }
    return id;
  }

  ok(message: string): void {
    this.showToast(message, 'ok');
  }

  error(message: string): void {
    this.showToast(message, 'err', { durationMs: 6000 });
  }

  warn(message: string): void {
    this.showToast(message, 'warn', { durationMs: 5000 });
  }

  dismissToast(id: number): void {
    const t = this.timers.get(id);
    if (t) {
      clearTimeout(t);
      this.timers.delete(id);
    }
    this.toasts.update(list => list.filter(x => x.id !== id));
  }

  triggerUndo(id: number): void {
    const item = this.toasts().find(x => x.id === id);
    if (!item?.onUndo) return;
    const fn = item.onUndo;
    this.dismissToast(id);
    fn();
  }

  confirm(opts: ConfirmOptions): Promise<boolean> {
    const prev = this.confirmState();
    if (prev) prev.resolve(false);

    return new Promise<boolean>(resolve => {
      this.confirmState.set({
        ...opts,
        confirmLabel: opts.confirmLabel ?? (opts.danger ? 'Delete' : 'Confirm'),
        cancelLabel: opts.cancelLabel ?? 'Cancel',
        resolve,
      });
    });
  }

  resolveConfirm(ok: boolean): void {
    const cur = this.confirmState();
    if (!cur) return;
    this.confirmState.set(null);
    cur.resolve(ok);
  }

  extractError(err: unknown, fallback: string): string {
    const e = err as { error?: { detail?: string; error?: string; errors?: string[] }; message?: string } | null;
    if (e?.error?.detail) return e.error.detail;
    if (e?.error?.error) return e.error.error;
    if (Array.isArray(e?.error?.errors) && e.error.errors.length > 0) return e.error.errors.join(' | ');
    if (e?.message) return e.message;
    return fallback;
  }
}
