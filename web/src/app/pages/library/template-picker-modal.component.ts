import { ChangeDetectionStrategy, Component, HostListener, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Asset, DescriptorBinding, WorkflowTemplate } from '../../core/models';
import { matchTemplatesForAsset } from './template-binding.utils';

@Component({
  selector: 'app-template-picker-modal',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (asset(); as a) {
      <div class="picker-backdrop" data-testid="use-in-template-modal" (click)="closed.emit()">
        <div class="picker-dialog card" (click)="$event.stopPropagation()">
          <div class="picker-header">
            <div>
              <h3>Use in Template</h3>
              <div class="muted">{{ a.originalFileName }} · {{ a.mediaType }}</div>
            </div>
            <button type="button" class="btn sm" (click)="closed.emit()" aria-label="Close template picker">✕</button>
          </div>

          <div class="picker-body">
            @if (matches().length === 0) {
              <div class="empty-box" data-testid="tpl-bind-empty">
                <p>No active template accepts <strong>{{ a.mediaType }}</strong> inputs.</p>
                <a class="btn primary sm" routerLink="/templates" (click)="closed.emit()">Browse &amp; Activate Templates →</a>
              </div>
            } @else {
              @for (m of matches(); track m.template.id) {
                <div class="tpl-row" [attr.data-testid]="'tpl-bind-row-' + m.template.key">
                  <div class="tpl-info">
                    <span class="tpl-name">{{ m.template.displayName || m.template.key }}</span>
                    <span class="badge">{{ m.template.kind }}</span>
                    <span class="muted">v{{ m.template.version }}</span>
                  </div>
                  @if (m.matchingSlots.length === 1) {
                    <button
                      type="button"
                      class="btn primary sm"
                      data-testid="tpl-bind-single-btn"
                      (click)="selectSlot.emit({ template: m.template, slot: m.matchingSlots[0], asset: a })">
                      Bind to {{ m.matchingSlots[0].label || m.matchingSlots[0].name }} &amp; Open Compose →
                    </button>
                  } @else {
                    <div class="slot-group">
                      <span class="muted">Bind to:</span>
                      @for (slot of m.matchingSlots; track slot.name) {
                        <button
                          type="button"
                          class="btn sm"
                          data-testid="tpl-bind-slot-btn"
                          (click)="selectSlot.emit({ template: m.template, slot, asset: a })">
                          {{ slot.label || slot.name }}
                        </button>
                      }
                    </div>
                  }
                </div>
              }
            }
          </div>
        </div>
      </div>
    }
  `,
  styles: [`
    .picker-backdrop {
      position: fixed; inset: 0; z-index: 1200;
      background: rgba(8, 10, 14, 0.72); backdrop-filter: blur(4px);
      display: grid; place-items: center; padding: 16px;
    }
    .picker-dialog {
      width: min(560px, 100%); max-height: 82vh; overflow-y: auto;
      display: flex; flex-direction: column; gap: 14px; padding: 18px;
    }
    .picker-header { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
    .picker-header h3 { margin: 0; font-size: 16px; }
    .picker-body { display: flex; flex-direction: column; gap: 10px; }
    .tpl-row {
      border: 1px solid var(--border); border-radius: 8px; padding: 10px 12px;
      display: flex; flex-direction: column; gap: 8px; background: var(--bg);
    }
    .tpl-info { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .tpl-name { font-weight: 600; font-size: 14px; }
    .slot-group { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .empty-box { text-align: center; padding: 18px; border: 1px dashed var(--border); border-radius: 8px; }
    .empty-box p { margin: 0 0 12px; color: var(--muted); }
    .muted { font-size: 12px; color: var(--muted); }
  `],
})
export class TemplatePickerModalComponent {
  readonly asset = input<Asset | null>(null);
  readonly templates = input<WorkflowTemplate[]>([]);

  readonly closed = output<void>();
  readonly selectSlot = output<{ template: WorkflowTemplate; slot: DescriptorBinding; asset: Asset }>();

  readonly matches = computed(() => {
    const a = this.asset();
    if (!a) return [];
    return matchTemplatesForAsset(a, this.templates());
  });

  @HostListener('document:keydown.escape')
  onEsc(): void {
    if (this.asset()) {
      this.closed.emit();
    }
  }
}
