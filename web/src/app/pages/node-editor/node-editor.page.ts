import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';
import { PipelineScope } from '../../core/models';
import { NodeEditorShellComponent } from '../../features/node-editor/node-editor-shell.component';

@Component({
  selector: 'app-node-editor-page',
  standalone: true,
  imports: [NodeEditorShellComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-node-editor-shell
      [scope]="scope()"
      [initialGraphId]="graphId()"
      [bootstrapAssetId]="sourceAssetId()"
      [bootstrapClipId]="sourceClipId()"
      [contextSceneBoardId]="sceneBoardId()"
      [contextSequenceId]="sequenceId()"
      [contextLookbookSubjectId]="lookbookSubjectId()"
      [contextShotCode]="shotCode()"
      [contextMaterialKitId]="materialKitId()"
      [contextReelId]="reelId()" />
  `,
})
export class NodeEditorPage {
  private readonly route = inject(ActivatedRoute);

  readonly graphId = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null });
  readonly rawScope = toSignal(this.route.queryParamMap.pipe(map(p => p.get('scope'))), { initialValue: null });
  readonly scope = computed<PipelineScope>(() => {
    const raw = (this.rawScope() ?? '').toLowerCase();
    if (raw === 'film') return 'Film';
    if (raw === 'reels') return 'Reels';
    return 'Generic';
  });

  readonly sourceAssetId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('sourceAssetId'))), { initialValue: null });
  readonly sourceClipId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('sourceClipId'))), { initialValue: null });
  readonly sceneBoardId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('sceneBoardId'))), { initialValue: null });
  readonly sequenceId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('sequenceId'))), { initialValue: null });
  readonly lookbookSubjectId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('lookbookSubjectId'))), { initialValue: null });
  readonly shotCode = toSignal(this.route.queryParamMap.pipe(map(p => p.get('shotCode'))), { initialValue: null });
  readonly materialKitId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('materialKitId'))), { initialValue: null });
  readonly reelId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('reelId'))), { initialValue: null });
}
