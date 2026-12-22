import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Asset,
  CheckServerTemplateResponse,
  ClipPageResponse,
  ClipsResponse,
  CreatePipelineRequest,
  FilmSequenceDetail,
  FilmSequenceProfile,
  FilmSequenceSummary,
  ImportPipelineRequest,
  LookbookSubject,
  MaterialKit,
  OutputClip,
  PipelineExportDto,
  PipelineGraphDetail,
  PipelineGraphJson,
  PipelineGraphSummary,
  PipelineRunDto,
  PipelineRunSummaryDto,
  PipelineScope,
  PipelineStarterDto,
  PipelineValidationResult,
  PresetExportDto,
  PromptPreset,
  QueueJob,
  QueueResponse,
  ReelCueSheetResponse,
  ReelDraftDetail,
  ReelDraftSummary,
  ReelRecipe,
  ResumePipelineRunRequest,
  RetriedJobPair,
  RetryFailedJobsRequest,
  RetryFailedJobsResponse,
  SceneBoard,
  SceneBeatInput,
  SeedDefaultsResponse,
  ServerCatalogResponse,
  ServerStatus,
  SetTemplateActiveResponse,
  ShotArchetype,
  SmokeTestTemplateResponse,
  StartPipelineRunRequest,
  TaxonomyItemDto,
  TaxonomyPackDto,
  TemplateDetail,
  UpdatePipelineRequest,
  UpsertTaxonomyItemRequest,
  WorkflowTemplate,
} from './models';

@Injectable({ providedIn: 'root' })
export class StudioApiService {
  private readonly http = inject(HttpClient);

  getServerStatus(): Observable<ServerStatus> {
    return this.http.get<ServerStatus>('/api/server/status');
  }

  freeVram(): Observable<{ freed: boolean }> {
    return this.http.post<{ freed: boolean }>('/api/server/free', {});
  }

  // Templates
  getTemplates(activeOnly = false, includeInactive = false): Observable<WorkflowTemplate[]> {
    let params = new HttpParams();
    if (activeOnly) params = params.set('activeOnly', 'true');
    if (includeInactive) params = params.set('includeInactive', 'true');
    return this.http.get<WorkflowTemplate[]>('/api/templates', { params });
  }

  setTemplateActive(id: string, isActive: boolean): Observable<SetTemplateActiveResponse> {
    return this.http.patch<SetTemplateActiveResponse>(`/api/templates/${id}/active`, { isActive });
  }

  validateTemplate(workflowJson: string, descriptorJson: string): Observable<{ isValid: boolean; errors: string[]; warnings: string[] }> {
    return this.http.post<{ isValid: boolean; errors: string[]; warnings: string[] }>('/api/templates/validate', {
      workflowJson,
      descriptorJson,
    });
  }

  importTemplate(workflowJson: string, descriptorJson: string, activate = true, notes?: string | null): Observable<WorkflowTemplate> {
    return this.http.post<WorkflowTemplate>('/api/templates/import', {
      workflowJson,
      descriptorJson,
      activate,
      notes: notes?.trim() ? notes.trim() : undefined,
    });
  }

  getTemplateSchema(): Observable<Record<string, unknown>> {
    return this.http.get<Record<string, unknown>>('/api/templates/schema');
  }

  getTemplateDetail(id: string): Observable<TemplateDetail> {
    return this.http.get<TemplateDetail>(`/api/templates/${id}`);
  }

  dryRunTemplate(id: string, parameters: Record<string, unknown>, assets?: Record<string, string[]>): Observable<{
    workflow: Record<string, unknown>;
    writes: { address: string; oldValue: unknown; newValue: unknown }[];
  }> {
    return this.http.post<{
      workflow: Record<string, unknown>;
      writes: { address: string; oldValue: unknown; newValue: unknown }[];
    }>(`/api/templates/${id}/dry-run`, { parameters, assets });
  }

  checkTemplateServer(id: string): Observable<CheckServerTemplateResponse> {
    return this.http.post<CheckServerTemplateResponse>(`/api/templates/${id}/check-server`, {});
  }

  getTemplateServerCatalog(): Observable<ServerCatalogResponse> {
    return this.http.get<ServerCatalogResponse>('/api/templates/server-catalog');
  }

  smokeTestTemplate(id: string, body?: { prompt?: string; maxSteps?: number }): Observable<SmokeTestTemplateResponse> {
    return this.http.post<SmokeTestTemplateResponse>(`/api/templates/${id}/smoke-test`, body ?? {});
  }

  // Assets
  getAssets(mediaType?: string, q?: string): Observable<{ items: Asset[]; nextCursor?: string }> {
    let params = new HttpParams();
    if (mediaType) params = params.set('mediaType', mediaType);
    if (q) params = params.set('q', q);
    return this.http.get<{ items: Asset[]; nextCursor?: string }>('/api/assets', { params });
  }

  getAsset(id: string): Observable<Asset> {
    return this.http.get<Asset>(`/api/assets/${id}`);
  }

  uploadAsset(
    file: File,
    opts?: {
      materialKitId?: string;
      suggestedArchetype?: ShotArchetype;
      isReusableMotionRef?: boolean;
      sceneBoardId?: string;
      lookbookSubjectId?: string;
      shotCode?: string;
    }
  ): Observable<Asset> {
    const form = new FormData();
    form.append('file', file);
    if (opts?.materialKitId) form.append('materialKitId', opts.materialKitId);
    if (opts?.suggestedArchetype) form.append('suggestedArchetype', opts.suggestedArchetype);
    if (opts?.isReusableMotionRef) form.append('isReusableMotionRef', 'true');
    if (opts?.sceneBoardId) form.append('sceneBoardId', opts.sceneBoardId);
    if (opts?.lookbookSubjectId) form.append('lookbookSubjectId', opts.lookbookSubjectId);
    if (opts?.shotCode) form.append('shotCode', opts.shotCode);
    return this.http.post<Asset>('/api/assets', form);
  }

  deleteAsset(id: string): Observable<void> {
    return this.http.delete<void>(`/api/assets/${id}`);
  }

  // Jobs & Batches
  createJob(
    templateId: string,
    params: Record<string, unknown>,
    assets?: Record<string, string[]>,
    opts?: { presetKeys?: string[]; cameraMetaJson?: string; sceneBoardId?: string; shotCode?: string; lookbookSubjectId?: string }
  ): Observable<QueueJob> {
    return this.http.post<QueueJob>('/api/jobs', {
      templateId,
      params,
      assets,
      presetKeys: opts?.presetKeys,
      cameraMetaJson: opts?.cameraMetaJson,
      sceneBoardId: opts?.sceneBoardId,
      shotCode: opts?.shotCode,
      lookbookSubjectId: opts?.lookbookSubjectId,
    });
  }

  // Presets
  getPresets(category?: string): Observable<PromptPreset[]> {
    const params = category ? new HttpParams().set('category', category) : undefined;
    return this.http.get<PromptPreset[]>('/api/presets', { params });
  }

  createPreset(body: {
    category?: string;
    label: string;
    promptFragment: string;
    packKey?: string;
    key?: string;
    cameraMetaJson?: string;
  }): Observable<PromptPreset> {
    return this.http.post<PromptPreset>('/api/presets', body);
  }

  updatePreset(
    id: string,
    body: {
      category?: string;
      label: string;
      promptFragment: string;
      packKey?: string;
      key?: string;
      cameraMetaJson?: string;
    }
  ): Observable<PromptPreset> {
    return this.http.put<PromptPreset>(`/api/presets/${id}`, body);
  }

  deletePreset(id: string): Observable<void> {
    return this.http.delete<void>(`/api/presets/${id}`);
  }

  exportPresets(packKey?: string): Observable<PresetExportDto> {
    const params = packKey ? new HttpParams().set('packKey', packKey) : undefined;
    return this.http.get<PresetExportDto>('/api/presets/export', { params });
  }

  importPresets(presets: { category?: string; label: string; promptFragment: string; packKey?: string; key?: string; cameraMetaJson?: string }[]): Observable<{ createdCount: number; updatedCount: number }> {
    return this.http.post<{ createdCount: number; updatedCount: number }>('/api/presets/import', { presets });
  }

  previewBatch(matrix: Record<string, unknown>): Observable<{ count: number; cappedAt: number; jobs: unknown[]; warnings: string[] }> {
    return this.http.post<{ count: number; cappedAt: number; jobs: unknown[]; warnings: string[] }>('/api/batches/preview', matrix);
  }

  createBatch(matrix: Record<string, unknown>): Observable<{ id: string; name: string; jobCount: number }> {
    return this.http.post<{ id: string; name: string; jobCount: number }>('/api/batches', matrix);
  }

  // Queue
  getQueue(): Observable<QueueResponse> {
    return this.http.get<QueueResponse>('/api/queue');
  }

  pauseQueue(): Observable<{ paused: boolean }> {
    return this.http.post<{ paused: boolean }>('/api/queue/pause', {});
  }

  resumeQueue(): Observable<{ paused: boolean }> {
    return this.http.post<{ paused: boolean }>('/api/queue/resume', {});
  }

  retryAndResumeQueue(body?: { retryFailedJobs?: boolean; templateId?: string }): Observable<{ paused: boolean; retriedCount: number; retriedJobIds: string[] }> {
    return this.http.post<{ paused: boolean; retriedCount: number; retriedJobIds: string[] }>('/api/queue/retry-and-resume', body ?? {});
  }

  reorderQueue(jobId: string, beforeJobId?: string | null, afterJobId?: string | null): Observable<unknown> {
    return this.http.post('/api/queue/reorder', { jobId, beforeJobId, afterJobId });
  }

  clearPending(): Observable<{ cancelled: number }> {
    return this.http.post<{ cancelled: number }>('/api/queue/clear-pending', {});
  }

  cancelJob(id: string): Observable<unknown> {
    return this.http.post(`/api/jobs/${id}/cancel`, {});
  }

  retryJob(id: string): Observable<unknown> {
    return this.http.post(`/api/jobs/${id}/retry`, {});
  }

  retryFailedJobs(req: RetryFailedJobsRequest): Observable<RetryFailedJobsResponse> {
    return this.http.post<RetryFailedJobsResponse>('/api/jobs/retry-failed', req);
  }

  deleteJob(id: string): Observable<void> {
    return this.http.delete<void>(`/api/jobs/${id}`);
  }

  // Clips
  getClips(opts: {
    status?: string;
    mediaType?: string;
    tag?: string;
    collection?: string;
    materialKitId?: string;
    sceneBoardId?: string;
    shotArchetype?: string;
    q?: string;
    sort?: string;
    cursor?: string;
    limit?: number;
  } = {}): Observable<ClipsResponse> {
    let params = new HttpParams();
    if (opts.status) params = params.set('status', opts.status);
    if (opts.mediaType) params = params.set('mediaType', opts.mediaType);
    if (opts.tag) params = params.set('tag', opts.tag);
    if (opts.collection) params = params.set('collection', opts.collection);
    if (opts.materialKitId) params = params.set('materialKitId', opts.materialKitId);
    if (opts.sceneBoardId) params = params.set('sceneBoardId', opts.sceneBoardId);
    if (opts.shotArchetype) params = params.set('shotArchetype', opts.shotArchetype);
    if (opts.q) params = params.set('q', opts.q);
    if (opts.sort) params = params.set('sort', opts.sort);
    if (opts.cursor) params = params.set('cursor', opts.cursor);
    if (opts.limit) params = params.set('limit', String(opts.limit));
    return this.http.get<ClipsResponse>('/api/clips', { params });
  }

  getClipsPaged(opts: {
    status?: string;
    mediaType?: string;
    tag?: string;
    collection?: string;
    collectionId?: string;
    materialKitId?: string;
    sceneBoardId?: string;
    shotArchetype?: string;
    q?: string;
    cursor?: string;
    limit?: number;
  } = {}): Observable<ClipPageResponse> {
    let params = new HttpParams();
    if (opts.status) params = params.set('status', opts.status);
    if (opts.mediaType) params = params.set('mediaType', opts.mediaType);
    if (opts.tag) params = params.set('tag', opts.tag);
    if (opts.collection) params = params.set('collection', opts.collection);
    if (opts.collectionId) params = params.set('collectionId', opts.collectionId);
    if (opts.materialKitId) params = params.set('materialKitId', opts.materialKitId);
    if (opts.sceneBoardId) params = params.set('sceneBoardId', opts.sceneBoardId);
    if (opts.shotArchetype) params = params.set('shotArchetype', opts.shotArchetype);
    if (opts.q) params = params.set('q', opts.q);
    if (opts.cursor) params = params.set('cursor', opts.cursor);
    if (opts.limit) params = params.set('limit', String(opts.limit));
    return this.http.get<ClipPageResponse>('/api/clips/paged', { params });
  }

  getClipDetail(id: string): Observable<{ clip: OutputClip; children: { id: string; seed?: number; posterUrl: string }[] }> {
    return this.http.get<{ clip: OutputClip; children: { id: string; seed?: number; posterUrl: string }[] }>(`/api/clips/${id}`);
  }

  patchClip(
    id: string,
    body: {
      status?: string;
      note?: string;
      publishedUrl?: string;
      tags?: string[];
      materialKitId?: string;
      clearMaterialKit?: boolean;
      shotArchetype?: string;
      clearShotArchetype?: boolean;
      visualCueSummary?: string;
      sceneBoardId?: string;
      clearSceneBoard?: boolean;
      lookbookSubjectId?: string;
      clearLookbookSubject?: boolean;
      shotCode?: string;
    }
  ): Observable<OutputClip> {
    return this.http.patch<OutputClip>(`/api/clips/${id}`, body);
  }

  bulkClips(body: { ids: string[]; status?: string; addTag?: string; collectionId?: string }): Observable<{ updated: number }> {
    return this.http.post<{ updated: number }>('/api/clips/bulk', body);
  }

  batchPatchClips(body: {
    ids: string[];
    status?: string;
    sceneBoardId?: string;
    clearSceneBoard?: boolean;
    shotCode?: string;
    autoNumberPrefix?: string;
    autoNumberStart?: number;
    autoNumberStep?: number;
    addTag?: string;
    collectionId?: string;
  }): Observable<{ updated: number }> {
    return this.http.patch<{ updated: number }>('/api/clips/batch', body);
  }

  getClipProvenance(id: string): Observable<Record<string, unknown>> {
    return this.http.get<Record<string, unknown>>(`/api/clips/${id}/provenance`);
  }

  rerunClip(id: string, seed: string | number = 'new'): Observable<QueueJob> {
    return this.http.post<QueueJob>(`/api/clips/${id}/rerun`, { seed: String(seed) });
  }

  extractFrame(id: string, atMs: number): Observable<Asset> {
    return this.http.post<Asset>(`/api/clips/${id}/extract-frame`, { atMs });
  }

  captureAssetFrame(id: string, atMs: number): Observable<Asset> {
    return this.http.post<Asset>(`/api/assets/${id}/capture-frame`, { atMs });
  }

  promoteClipToAsset(id: string): Observable<Asset> {
    return this.http.post<Asset>(`/api/clips/${id}/promote-asset`, {});
  }

  // Collections & Tags
  getCollections(): Observable<{ id: string; name: string }[]> {
    return this.http.get<{ id: string; name: string }[]>('/api/collections');
  }

  createCollection(name: string): Observable<{ id: string; name: string }> {
    return this.http.post<{ id: string; name: string }>('/api/collections', { name });
  }

  getTags(): Observable<{ id: string; name: string }[]> {
    return this.http.get<{ id: string; name: string }[]>('/api/tags');
  }

  // Material Kits
  getMaterialKits(): Observable<MaterialKit[]> {
    return this.http.get<MaterialKit[]>('/api/material-kits');
  }

  getMaterialKit(id: string): Observable<{ kit: MaterialKit; assets: Asset[]; clips: OutputClip[] }> {
    return this.http.get<{ kit: MaterialKit; assets: Asset[]; clips: OutputClip[] }>(`/api/material-kits/${id}`);
  }

  createMaterialKit(body: {
    nameEn: string;
    nameFa: string;
    slug?: string;
    category?: string;
    preferredRecipeId?: string;
    sellingPoints?: string[];
    hookClaimFa?: string;
    durabilityClaimFa?: string;
    useCaseClaimFa?: string;
    luxuryClaimFa?: string;
    comparisonClaimFa?: string;
    ctaTextFa?: string;
    defaultAspectRatio?: string;
  }): Observable<MaterialKit> {
    return this.http.post<MaterialKit>('/api/material-kits', body);
  }

  updateMaterialKit(
    id: string,
    body: {
      nameEn: string;
      nameFa: string;
      slug?: string;
      category?: string;
      preferredRecipeId?: string;
      sellingPoints?: string[];
      hookClaimFa?: string;
      durabilityClaimFa?: string;
      useCaseClaimFa?: string;
      luxuryClaimFa?: string;
      comparisonClaimFa?: string;
      ctaTextFa?: string;
      defaultAspectRatio?: string;
    }
  ): Observable<MaterialKit> {
    return this.http.put<MaterialKit>(`/api/material-kits/${id}`, body);
  }

  deleteMaterialKit(id: string): Observable<void> {
    return this.http.delete<void>(`/api/material-kits/${id}`);
  }

  enqueueMaterialKit(
    id: string,
    body: {
      workflowTemplateId: string;
      i2vTemplateId?: string;
      i2vFallbackToAnyKitImage?: boolean;
      seedsPerArchetype?: number;
      onlyMissingArchetypes?: boolean;
      recipeId?: string;
      archetypes?: string[];
    }
  ): Observable<{ enqueuedCount: number; i2vCount?: number; t2vCount?: number; jobIds: string[]; skippedArchetypes: string[] }> {
    return this.http.post<{ enqueuedCount: number; i2vCount?: number; t2vCount?: number; jobIds: string[]; skippedArchetypes: string[] }>(
      `/api/material-kits/${id}/enqueue-kit`,
      body
    );
  }

  importMaterialKitsCsv(file: File): Observable<{ createdCount: number; updatedCount: number; skippedCount: number; errors: string[] }> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<{ createdCount: number; updatedCount: number; skippedCount: number; errors: string[] }>(
      '/api/material-kits/import-csv',
      form
    );
  }

  enqueueBulkMaterialKits(body: {
    kitIds: string[];
    workflowTemplateId: string;
    i2vTemplateId?: string;
    i2vFallbackToAnyKitImage?: boolean;
    seedsPerArchetype?: number;
    maxTotalJobs?: number;
    onlyMissingArchetypes?: boolean;
  }): Observable<{ enqueuedCount: number; i2vCount?: number; t2vCount?: number; cappedByLimit: boolean; jobIds: string[]; perKitSummary: { kitId: string; nameEn: string; enqueued: number }[] }> {
    return this.http.post<{ enqueuedCount: number; i2vCount?: number; t2vCount?: number; cappedByLimit: boolean; jobIds: string[]; perKitSummary: { kitId: string; nameEn: string; enqueued: number }[] }>(
      '/api/material-kits/enqueue-bulk',
      body
    );
  }

  // Reels
  getReelRecipes(): Observable<ReelRecipe[]> {
    return this.http.get<ReelRecipe[]>('/api/reels/recipes');
  }

  autoDraftReel(body: {
    materialKitId: string;
    title?: string;
    targetDurationSec?: number;
    farsiWordsPerSec?: number;
    recipeId?: string;
  }): Observable<ReelDraftDetail> {
    return this.http.post<ReelDraftDetail>('/api/reels/auto-draft', body);
  }

  getReels(materialKitId?: string): Observable<ReelDraftSummary[]> {
    const params = materialKitId ? new HttpParams().set('materialKitId', materialKitId) : undefined;
    return this.http.get<ReelDraftSummary[]>('/api/reels', { params });
  }

  getReel(id: string): Observable<ReelDraftDetail> {
    return this.http.get<ReelDraftDetail>(`/api/reels/${id}`);
  }

  updateReelSlots(
    id: string,
    body: {
      title?: string;
      targetDurationSec?: number;
      farsiWordsPerSec?: number;
      slots?: {
        outputClipId: string;
        shotArchetype: string;
        trimStartSec: number;
        trimEndSec: number;
        visualCueOverride?: string | null;
        sellingPointIndex?: number | null;
      }[];
    }
  ): Observable<ReelDraftDetail> {
    return this.http.put<ReelDraftDetail>(`/api/reels/${id}/slots`, body);
  }

  deleteReel(id: string): Observable<void> {
    return this.http.delete<void>(`/api/reels/${id}`);
  }

  upscaleReelClips(id: string, upscaleTemplateId: string): Observable<{ queuedCount: number; skippedCount: number; jobIds: string[] }> {
    return this.http.post<{ queuedCount: number; skippedCount: number; jobIds: string[] }>(
      `/api/reels/${id}/upscale-clips`,
      { upscaleTemplateId }
    );
  }

  assembleReel(id: string, preferUpscaled = true): Observable<ReelDraftDetail> {
    return this.http.post<ReelDraftDetail>(`/api/reels/${id}/assemble`, { preferUpscaled });
  }

  getReelCueSheet(id: string): Observable<ReelCueSheetResponse> {
    return this.http.get<ReelCueSheetResponse>(`/api/reels/${id}/cue-sheet`);
  }

  // Scene Boards & Lookbook Subjects (Film Studio Layer B2)
  getSceneBoards(): Observable<SceneBoard[]> {
    return this.http.get<SceneBoard[]>('/api/scene-boards');
  }

  getSceneBoard(id: string): Observable<{ board: SceneBoard; lookbooks: LookbookSubject[]; assets: Asset[]; clips: OutputClip[] }> {
    return this.http.get<{ board: SceneBoard; lookbooks: LookbookSubject[]; assets: Asset[]; clips: OutputClip[] }>(`/api/scene-boards/${id}`);
  }

  createSceneBoard(body: {
    title: string;
    sceneNumber?: string;
    slug?: string;
    synopsis?: string;
    locationNotes?: string;
    timeOfDay?: string;
    moodPaletteNotes?: string;
    defaultOutputProfile?: string;
    targetFps?: number;
  }): Observable<SceneBoard> {
    return this.http.post<SceneBoard>('/api/scene-boards', body);
  }

  updateSceneBoard(
    id: string,
    body: {
      title: string;
      sceneNumber?: string;
      slug?: string;
      synopsis?: string;
      locationNotes?: string;
      timeOfDay?: string;
      moodPaletteNotes?: string;
      defaultOutputProfile?: string;
      targetFps?: number;
    }
  ): Observable<SceneBoard> {
    return this.http.put<SceneBoard>(`/api/scene-boards/${id}`, body);
  }

  deleteSceneBoard(id: string): Observable<void> {
    return this.http.delete<void>(`/api/scene-boards/${id}`);
  }

  getLookbooks(sceneBoardId?: string): Observable<LookbookSubject[]> {
    const params = sceneBoardId ? new HttpParams().set('sceneBoardId', sceneBoardId) : undefined;
    return this.http.get<LookbookSubject[]>('/api/scene-boards/lookbooks', { params });
  }

  createLookbookSubject(
    sceneBoardId: string,
    body: {
      kind?: string;
      name: string;
      slug?: string;
      promptAnchorText: string;
      notes?: string;
      primaryReferenceAssetId?: string;
    }
  ): Observable<LookbookSubject> {
    return this.http.post<LookbookSubject>(`/api/scene-boards/${sceneBoardId}/lookbooks`, body);
  }

  updateLookbookSubject(
    subjectId: string,
    body: {
      kind?: string;
      name: string;
      slug?: string;
      promptAnchorText: string;
      notes?: string;
      primaryReferenceAssetId?: string;
    }
  ): Observable<LookbookSubject> {
    return this.http.put<LookbookSubject>(`/api/scene-boards/lookbooks/${subjectId}`, body);
  }

  deleteLookbookSubject(subjectId: string): Observable<void> {
    return this.http.delete<void>(`/api/scene-boards/lookbooks/${subjectId}`);
  }

  enqueueSceneExploration(
    sceneBoardId: string,
    body: {
      workflowTemplateId: string;
      i2vTemplateId?: string;
      lookbookSubjectId?: string;
      shotCode?: string;
      prompts?: string[];
      presetKeys?: string[];
      seedsPerPrompt?: number;
      aspectRatio?: string;
      useLookbookReference?: boolean;
      beats?: SceneBeatInput[];
      autoIncrementShotCodes?: boolean;
      startShotNumber?: number;
      shotStep?: number;
    }
  ): Observable<{ enqueuedCount: number; i2vCount: number; t2vCount: number; jobIds: string[] }> {
    return this.http.post<{ enqueuedCount: number; i2vCount: number; t2vCount: number; jobIds: string[] }>(
      `/api/scene-boards/${sceneBoardId}/enqueue-exploration`,
      body
    );
  }

  importSceneBoardTake(
    sceneBoardId: string,
    file: File,
    opts?: {
      shotCode?: string;
      status?: string;
      prompt?: string;
      note?: string;
      lookbookSubjectId?: string;
    }
  ): Observable<OutputClip> {
    const fd = new FormData();
    fd.append('file', file);
    if (opts?.shotCode) fd.append('shotCode', opts.shotCode);
    if (opts?.status) fd.append('status', opts.status);
    if (opts?.prompt) fd.append('prompt', opts.prompt);
    if (opts?.note) fd.append('note', opts.note);
    if (opts?.lookbookSubjectId) fd.append('lookbookSubjectId', opts.lookbookSubjectId);
    return this.http.post<OutputClip>(`/api/scene-boards/${sceneBoardId}/import-take`, fd);
  }

  // Film Sequences (Animatics & NLE Export - Layer B2)
  getFilmSequenceProfiles(): Observable<FilmSequenceProfile[]> {
    return this.http.get<FilmSequenceProfile[]>('/api/film-sequences/profiles');
  }

  getFilmSequences(sceneBoardId?: string): Observable<FilmSequenceSummary[]> {
    const params = sceneBoardId ? new HttpParams().set('sceneBoardId', sceneBoardId) : undefined;
    return this.http.get<FilmSequenceSummary[]>('/api/film-sequences', { params });
  }

  getFilmSequence(id: string): Observable<FilmSequenceDetail> {
    return this.http.get<FilmSequenceDetail>(`/api/film-sequences/${id}`);
  }

  getOtioExportUrl(id: string, uriMode: 'absolute' | 'relative' = 'absolute'): string {
    return uriMode === 'relative'
      ? `/api/film-sequences/${id}/export.otio?uriMode=relative`
      : `/api/film-sequences/${id}/export.otio`;
  }

  createFilmSequence(body: {
    title: string;
    sceneBoardId?: string;
    outputProfile?: string;
    scaleMode?: string;
    targetFps?: number;
    burnInSlate?: boolean;
    preferUpscaled?: boolean;
    clipIds?: string[];
  }): Observable<FilmSequenceDetail> {
    return this.http.post<FilmSequenceDetail>('/api/film-sequences', body);
  }

  updateFilmSequence(
    id: string,
    body: {
      title?: string;
      sceneBoardId?: string | null;
      clearSceneBoard?: boolean;
      outputProfile?: string;
      scaleMode?: string;
      targetFps?: number;
      burnInSlate?: boolean;
      preferUpscaled?: boolean;
      shots?: {
        outputClipId: string;
        shotCode?: string | null;
        directorNote?: string | null;
        trimStartSec: number;
        trimEndSec: number;
        holdDurationSec: number;
      }[];
    }
  ): Observable<FilmSequenceDetail> {
    return this.http.put<FilmSequenceDetail>(`/api/film-sequences/${id}`, body);
  }

  deleteFilmSequence(id: string): Observable<void> {
    return this.http.delete<void>(`/api/film-sequences/${id}`);
  }

  upscaleFilmSequenceShots(id: string, upscaleTemplateId: string): Observable<{ queuedCount: number; skippedCount: number; jobIds: string[] }> {
    return this.http.post<{ queuedCount: number; skippedCount: number; jobIds: string[] }>(
      `/api/film-sequences/${id}/upscale-shots`,
      { upscaleTemplateId }
    );
  }

  assembleFilmSequence(id: string, body?: { preferUpscaled?: boolean; burnInSlate?: boolean }): Observable<FilmSequenceDetail> {
    return this.http.post<FilmSequenceDetail>(`/api/film-sequences/${id}/assemble`, body ?? {});
  }

  // Dynamic Taxonomies
  getTaxonomies(opts?: { domain?: string; groupKey?: string; includeInactive?: boolean }): Observable<TaxonomyItemDto[]> {
    let params = new HttpParams();
    if (opts?.domain) params = params.set('domain', opts.domain);
    if (opts?.groupKey) params = params.set('groupKey', opts.groupKey);
    if (opts?.includeInactive) params = params.set('includeInactive', 'true');
    return this.http.get<TaxonomyItemDto[]>('/api/taxonomies', { params });
  }

  createTaxonomyItem(groupKey: string, body: UpsertTaxonomyItemRequest): Observable<TaxonomyItemDto> {
    return this.http.post<TaxonomyItemDto>(`/api/taxonomies/${groupKey}`, body);
  }

  updateTaxonomyItem(groupKey: string, id: string, body: UpsertTaxonomyItemRequest): Observable<TaxonomyItemDto> {
    return this.http.put<TaxonomyItemDto>(`/api/taxonomies/${groupKey}/${id}`, body);
  }

  setTaxonomyItemActive(groupKey: string, id: string, isActive: boolean): Observable<{ id: string; isActive: boolean; updatedAtUtc: string }> {
    return this.http.patch<{ id: string; isActive: boolean; updatedAtUtc: string }>(`/api/taxonomies/${groupKey}/${id}/active`, { isActive });
  }

  deleteTaxonomyItem(groupKey: string, id: string): Observable<void> {
    return this.http.delete<void>(`/api/taxonomies/${groupKey}/${id}`);
  }

  seedTaxonomyDefaults(): Observable<SeedDefaultsResponse> {
    return this.http.post<SeedDefaultsResponse>('/api/taxonomies/seed-defaults', {});
  }

  exportTaxonomies(domain?: string): Observable<TaxonomyPackDto> {
    const params = domain ? new HttpParams().set('domain', domain) : undefined;
    return this.http.get<TaxonomyPackDto>('/api/taxonomies/export', { params });
  }

  importTaxonomies(items: unknown[], overwriteExisting = false): Observable<{ createdCount: number; updatedCount: number; skippedCount: number }> {
    return this.http.post<{ createdCount: number; updatedCount: number; skippedCount: number }>('/api/taxonomies/import', {
      items,
      overwriteExisting,
    });
  }

  // Pipelines / Node Editor (14 routes)
  getPipelineStarters(scope?: PipelineScope): Observable<PipelineStarterDto[]> {
    const params = scope ? new HttpParams().set('scope', scope) : undefined;
    return this.http.get<PipelineStarterDto[]>('/api/pipelines/starters', { params });
  }

  getPipelines(opts?: { scope?: PipelineScope; sceneBoardId?: string; materialKitId?: string }): Observable<PipelineGraphSummary[]> {
    let params = new HttpParams();
    if (opts?.scope) params = params.set('scope', opts.scope);
    if (opts?.sceneBoardId) params = params.set('sceneBoardId', opts.sceneBoardId);
    if (opts?.materialKitId) params = params.set('materialKitId', opts.materialKitId);
    return this.http.get<PipelineGraphSummary[]>('/api/pipelines', { params });
  }

  getPipeline(id: string): Observable<PipelineGraphDetail> {
    return this.http.get<PipelineGraphDetail>(`/api/pipelines/${id}`);
  }

  createPipeline(body: CreatePipelineRequest): Observable<PipelineGraphDetail> {
    return this.http.post<PipelineGraphDetail>('/api/pipelines', body);
  }

  updatePipeline(id: string, body: UpdatePipelineRequest): Observable<PipelineGraphDetail> {
    return this.http.put<PipelineGraphDetail>(`/api/pipelines/${id}`, body);
  }

  deletePipeline(id: string): Observable<void> {
    return this.http.delete<void>(`/api/pipelines/${id}`);
  }

  exportPipeline(id: string): Observable<PipelineExportDto> {
    return this.http.get<PipelineExportDto>(`/api/pipelines/${id}/export.json`);
  }

  importPipeline(body: ImportPipelineRequest): Observable<PipelineGraphDetail> {
    return this.http.post<PipelineGraphDetail>('/api/pipelines/import', body);
  }

  validatePipeline(id: string, graphOverride?: PipelineGraphJson | null): Observable<PipelineValidationResult> {
    return this.http.post<PipelineValidationResult>(`/api/pipelines/${id}/validate`, graphOverride ?? null);
  }

  startPipelineRun(id: string, body?: StartPipelineRunRequest): Observable<PipelineRunDto> {
    return this.http.post<PipelineRunDto>(`/api/pipelines/${id}/run`, body ?? { mode: 'Full' });
  }

  getPipelineRuns(id: string): Observable<PipelineRunSummaryDto[]> {
    return this.http.get<PipelineRunSummaryDto[]>(`/api/pipelines/${id}/runs`);
  }

  getPipelineRun(runId: string): Observable<PipelineRunDto> {
    return this.http.get<PipelineRunDto>(`/api/pipeline-runs/${runId}`);
  }

  cancelPipelineRun(runId: string): Observable<PipelineRunDto> {
    return this.http.post<PipelineRunDto>(`/api/pipeline-runs/${runId}/cancel`, {});
  }

  resumePipelineRunFrom(runId: string, nodeId: string, body?: ResumePipelineRunRequest): Observable<PipelineRunDto> {
    return this.http.post<PipelineRunDto>(
      `/api/pipeline-runs/${runId}/resume-from/${encodeURIComponent(nodeId)}`,
      body ?? { retryFailedQueueJobs: true, bypassCacheFromNode: true },
    );
  }
}
