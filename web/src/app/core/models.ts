export interface QueuePauseDetails {
  failedJobId?: string | null;
  templateId?: string | null;
  templateKey?: string | null;
  sceneBoardId?: string | null;
  shotCode?: string | null;
  failureKind?: string | null;
  lastError?: string | null;
  consecutiveFailures: number;
  pausedAtUtc: string;
}

export interface ServerStatus {
  state: 'Unknown' | 'Connected' | 'Degraded' | 'Disconnected';
  latencyMs?: number | null;
  vramTotal?: number | null;
  vramFree?: number | null;
  comfyVersion?: string | null;
  mode: string;
  lastSeenAt?: string | null;
  lastError?: string | null;
  queuePaused: boolean;
  queuePausedReason?: string | null;
  queuePauseDetails?: QueuePauseDetails | null;
}

export interface DescriptorBinding {
  name: string;
  label?: string;
  type: 'string' | 'text' | 'int' | 'float' | 'bool' | 'enum' | 'seed' | 'media';
  required?: boolean;
  default?: unknown;
  constraints?: {
    min?: number;
    max?: number;
    step?: number;
    maxLength?: number;
    values?: unknown[];
  };
  media?: {
    accepts: ('Image' | 'Video' | 'Audio')[];
    cardinality?: { min: number; max: number };
  };
  targets?: { ref?: string; jsonPath?: string }[];
  ui?: {
    group?: string;
    order?: number;
    multiline?: boolean;
    unit?: string;
  };
}

export interface DescriptorOutput {
  name: string;
  mediaType: 'Video' | 'Audio' | 'Image';
  primary?: boolean;
}

export interface WorkflowTemplate {
  id: string;
  key: string;
  version: number;
  kind: 't2v' | 'i2v' | 'r2v' | 'other';
  displayName: string;
  isActive: boolean;
  notes?: string;
  workflowSha256?: string;
  createdAt: string;
  descriptor: {
    schemaVersion: number;
    key: string;
    kind: string;
    displayName?: string;
    bindings: DescriptorBinding[];
    outputs?: DescriptorOutput[];
  };
  warnings?: string[];
}

export interface TemplateDetail {
  id: string;
  key: string;
  version: number;
  kind: 't2v' | 'i2v' | 'r2v' | 'other';
  displayName: string;
  isActive: boolean;
  notes?: string | null;
  createdAt: string;
  workflowSha256: string;
  workflow: Record<string, unknown> | null;
  descriptor: Record<string, unknown> | null;
}

export interface CheckServerTemplateResponse {
  compatible: boolean;
  requiredClasses: string[];
  missingClasses: string[];
  isMockTemplate?: boolean;
  serverMode?: string;
  missingInputs?: string[] | null;
  missingModels?: string[] | null;
}

export interface ServerCatalogResponse {
  isMockServer: boolean;
  serverMode: string;
  unets: string[];
  clips: string[];
  clipTypes: string[];
  vaes: string[];
  checkpoints: string[];
  loras: string[];
  samplers: string[];
  schedulers: string[];
  detectedPipelines: string[];
}

export interface SmokeTestTemplateResponse {
  jobId: string;
  label: string;
  queueOrder: number;
  clampedParameters: Record<string, unknown>;
}

export interface Asset {
  id: string;
  projectId?: string;
  mediaType: 'Image' | 'Video' | 'Audio';
  originalFileName: string;
  sha256: string;
  sizeBytes: number;
  mimeType: string;
  width?: number;
  height?: number;
  durationMs?: number;
  fps?: number;
  hasAudio?: boolean;
  audioChannels?: number;
  origin: string;
  derivedFromClipId?: string;
  derivedFromAssetId?: string;
  derivedAtMs?: number;
  label?: string;
  materialKitId?: string | null;
  suggestedArchetype?: ShotArchetype | null;
  isReusableMotionRef?: boolean;
  sceneBoardId?: string | null;
  lookbookSubjectId?: string | null;
  lookbookSubjectIds?: string[];
  shotCode?: string | null;
  createdAt: string;
  contentUrl: string;
  thumbUrl?: string;
  tags: string[];
}

export interface QueueJob {
  id: string;
  projectId: string;
  batchId?: string;
  templateId: string;
  templateKey?: string;
  templateName?: string;
  label?: string;
  prompt?: string;
  seed?: number;
  state: 'Pending' | 'PreparingAssets' | 'Submitted' | 'Running' | 'Ingesting' | 'Completed' | 'Failed' | 'Cancelled';
  queueOrder: number;
  attemptCount: number;
  maxAttempts: number;
  cancelRequested: boolean;
  parentClipId?: string;
  failureKind?: string;
  lastError?: string;
  createdAt: string;
  startedAt?: string;
  completedAt?: string;
  assets: { role: string; ordinal: number; assetId: string; thumbUrl?: string }[];
  sceneBoardId?: string | null;
  lookbookSubjectId?: string | null;
  lookbookSubjectIds?: string[];
  shotCode?: string | null;
  presetKeys?: string[] | null;
}

export interface QueueResponse {
  paused: boolean;
  pausedReason?: string;
  pauseDetails?: QueuePauseDetails | null;
  items: QueueJob[];
}

export interface OutputClip {
  id: string;
  jobId: string;
  jobRunId: string;
  projectId: string;
  status: 'Inbox' | 'Starred' | 'Approved' | 'Published' | 'Archived';
  mediaType?: 'Image' | 'Video' | 'Audio';
  mimeType?: string;
  statusChangedAt: string;
  note?: string;
  publishedAt?: string;
  publishedUrl?: string;
  sizeBytes: number;
  durationMs: number;
  width: number;
  height: number;
  fps: number;
  videoCodec: string;
  hasAudio: boolean;
  audioCodec?: string;
  audioChannels?: number;
  prompt: string;
  seed?: number;
  templateKey: string;
  templateVersion: number;
  parentClipId?: string;
  materialKitId?: string | null;
  shotArchetype?: ShotArchetype | null;
  visualCueSummary?: string | null;
  sceneBoardId?: string | null;
  lookbookSubjectId?: string | null;
  lookbookSubjectIds?: string[];
  shotCode?: string | null;
  presetKeys?: string[];
  cameraMetaJson?: string | null;
  upscaleStatus?: 'None' | 'Queued' | 'Running' | 'Ready' | 'Failed';
  upscaledWidth?: number | null;
  upscaledHeight?: number | null;
  ingestedAt: string;
  videoUrl: string;
  mediaUrl?: string;
  posterUrl: string;
  tags: string[];
}

export interface ClipsResponse {
  items: OutputClip[];
  nextCursor?: string;
  statusCounts: Record<string, number>;
}

export interface ClipPageResponse {
  items: OutputClip[];
  nextCursor?: string | null;
  hasMore: boolean;
}

export interface SetTemplateActiveResponse {
  id: string;
  isActive: boolean;
  updatedAtUtc: string;
}

export interface RetryFailedJobsRequest {
  batchId?: string | null;
  jobIds?: string[] | null;
  limit?: number;
}

export interface RetriedJobPair {
  originalJobId: string;
  newJobId: string;
}

export interface SkippedRetryItem {
  jobId: string;
  reason: string;
}

export interface RetryFailedJobsResponse {
  retriedCount: number;
  skippedCount: number;
  retriedJobs: RetriedJobPair[];
  skipped: SkippedRetryItem[];
}

export interface JobProgressEvent {
  seq: number;
  jobId: string;
  runId: string;
  node?: string;
  step: number;
  maxStep: number;
  overallPct: number;
  etaSec?: number;
  sceneBoardId?: string | null;
  shotCode?: string | null;
}

export interface StudioAlertEvent {
  seq: number;
  level: string;
  code: string;
  message: string;
}

export type ShotArchetype = string;

export const SHOT_ARCHETYPES: { value: ShotArchetype; shortLabel: string; label: string }[] = [
  { value: 'HookMacro', shortLabel: 'Hook', label: '1. Hook Macro' },
  { value: 'HeroLuxury', shortLabel: 'Hero', label: '2. Hero Luxury' },
  { value: 'PovDemo', shortLabel: 'POV', label: '3. POV Demo' },
  { value: 'EdgeStrength', shortLabel: 'Edge', label: '4. Edge Strength' },
  { value: 'SwatchGrid', shortLabel: 'Swatch', label: '5. Swatch Grid' },
  { value: 'AmbientCloser', shortLabel: 'Closer', label: '6. Ambient Closer' },
  { value: 'DramaticReveal', shortLabel: 'Reveal', label: '7. Dramatic Reveal' },
  { value: 'TortureTest', shortLabel: 'Torture', label: '8. Torture Test' },
  { value: 'MaterialCompare', shortLabel: 'Compare', label: '9. Material Compare' },
  { value: 'BeforeAfterSpace', shortLabel: 'Before/After', label: '10. Before/After Space' },
  { value: 'HandPickSwatch', shortLabel: 'HandPick', label: '11. Hand-Pick Swatch' },
  { value: 'DetailInstall', shortLabel: 'Detail', label: '12. Detail Install' },
];

export type MaterialCategory = string;

export const MATERIAL_CATEGORIES: { value: MaterialCategory; label: string }[] = [
  { value: 'Glass', label: 'Glass' },
  { value: 'StoneAndMarble', label: 'Stone & Marble' },
  { value: 'WoodAndFluted', label: 'Wood & Fluted' },
  { value: 'WallPanel', label: 'Wall Panel' },
  { value: 'Flooring', label: 'Flooring' },
  { value: 'MetalAndHardware', label: 'Metal & Hardware' },
  { value: 'FabricAndAcoustic', label: 'Fabric & Acoustic' },
  { value: 'Other', label: 'Other' },
];

export interface ReelRecipe {
  id: string;
  name: string;
  description: string;
  totalDurationSec: number;
  steps: { archetype: ShotArchetype; durationSec: number }[];
}

export interface MaterialKit {
  id: string;
  nameEn: string;
  nameFa: string;
  slug: string;
  category: MaterialCategory;
  preferredRecipeId?: string | null;
  sellingPoints: string[];
  hookClaimFa?: string | null;
  durabilityClaimFa?: string | null;
  useCaseClaimFa?: string | null;
  luxuryClaimFa?: string | null;
  comparisonClaimFa?: string | null;
  ctaTextFa?: string | null;
  defaultAspectRatio: string;
  createdAt: string;
  updatedAt: string;
  coverage: Record<string, number>;
  coveredArchetypes: number;
  totalArchetypes: number;
  totalClips: number;
  assetCount: number;
  i2vReadyArchetypes?: string[];
}

export interface ReelSlotDto {
  id: string;
  orderIndex: number;
  outputClipId: string;
  shotArchetype: ShotArchetype;
  trimStartSec: number;
  trimEndSec: number;
  visualCueOverride?: string | null;
  sellingPointIndex?: number | null;
  clip?: {
    id: string;
    prompt: string;
    durationMs: number;
    width: number;
    height: number;
    status: string;
    upscaleStatus?: 'None' | 'Queued' | 'Running' | 'Ready' | 'Failed';
    upscaledWidth?: number | null;
    upscaledHeight?: number | null;
    videoUrl: string;
    posterUrl: string;
  } | null;
}

export interface ReelDraftSummary {
  id: string;
  materialKitId: string;
  materialNameEn?: string;
  materialNameFa?: string;
  title: string;
  targetDurationSec: number;
  farsiWordsPerSec: number;
  status: 'Draft' | 'Assembling' | 'Ready' | 'Failed' | 'Published';
  actualDurationSec?: number | null;
  errorMessage?: string | null;
  slotCount: number;
  plannedDurationSec: number;
  videoUrl?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface ReelDraftDetail {
  id: string;
  materialKitId: string;
  materialKit?: {
    id: string;
    nameEn: string;
    nameFa: string;
    slug: string;
    ctaTextFa?: string | null;
    sellingPoints: string[];
  } | null;
  title: string;
  targetDurationSec: number;
  farsiWordsPerSec: number;
  status: 'Draft' | 'Assembling' | 'Ready' | 'Failed' | 'Published';
  actualDurationSec?: number | null;
  errorMessage?: string | null;
  plannedDurationSec: number;
  videoUrl?: string | null;
  cueSheetUrl?: string | null;
  createdAt: string;
  updatedAt: string;
  slots: ReelSlotDto[];
}

export interface ReelBeatDto {
  orderIndex: number;
  slotId: string;
  clipId: string;
  archetype: string;
  startSec: number;
  endSec: number;
  durationSec: number;
  timecodeRange: string;
  maxFarsiWords: number;
  visualCue: string;
  sellingPoint: string;
  rtlCaptionStub: string;
}

export interface ReelCueSheetResponse {
  cueSheet: {
    reelId: string;
    title: string;
    materialKitId: string;
    materialNameEn: string;
    materialNameFa: string;
    ctaTextFa?: string | null;
    totalDurationSec: number;
    farsiWordsPerSec: number;
    totalMaxFarsiWords: number;
    beats: ReelBeatDto[];
  };
  elevenLabsPromptMarkdown: string;
}

export type PresetCategory = string;

export interface PromptPreset {
  id: string;
  projectId?: string | null;
  packKey: string;
  category: PresetCategory;
  key: string;
  label: string;
  promptFragment: string;
  cameraMetaJson?: string | null;
  isBuiltIn: boolean;
  sortOrder: number;
  createdAt: string;
}

export type LookbookKind = string;

export type TaxonomyGroupKey =
  | 'shot-archetype'
  | 'material-category'
  | 'preset-category'
  | 'lookbook-kind';

export interface TaxonomyItemDto {
  id: string;
  domain: string;
  groupKey: TaxonomyGroupKey | string;
  code: string;
  legacyName?: string | null;
  legacyIntId?: number | null;
  displayNameEn: string;
  displayNameFa?: string | null;
  shortLabel?: string | null;
  badgeColor?: string | null;
  sortOrder: number;
  isSystem: boolean;
  isActive: boolean;
  metadata: Record<string, unknown>;
  createdAt: string;
  updatedAt: string;
}

export interface UpsertTaxonomyItemRequest {
  domain?: string;
  code?: string;
  displayNameEn: string;
  displayNameFa?: string | null;
  shortLabel?: string | null;
  badgeColor?: string | null;
  sortOrder?: number | null;
  isActive?: boolean | null;
  metadata?: Record<string, unknown>;
}

export interface SeedDefaultsResponse {
  addedCount: number;
  existingCount: number;
}

export interface TaxonomyPackDto {
  schemaVersion: number;
  exportedAtUtc: string;
  items: TaxonomyItemDto[];
}

export interface SceneBoard {
  id: string;
  projectId: string;
  title: string;
  sceneNumber: string;
  slug: string;
  synopsis?: string | null;
  locationNotes?: string | null;
  timeOfDay?: string | null;
  moodPaletteNotes?: string | null;
  defaultOutputProfile: string;
  targetFps: number;
  createdAt: string;
  updatedAt: string;
  totalClips: number;
  imageCount: number;
  videoCount: number;
  assetCount: number;
  lookbookCount: number;
}

export interface LookbookSubject {
  id: string;
  projectId: string;
  sceneBoardId?: string | null;
  kind: LookbookKind;
  name: string;
  slug: string;
  promptAnchorText: string;
  notes?: string | null;
  primaryReferenceAssetId?: string | null;
  primaryReferenceThumbUrl?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface SceneBeatInput {
  shotCode?: string | null;
  prompt: string;
  lookbookSubjectIds?: string[];
  presetKeys?: string[];
  seedsPerBeat?: number;
  referenceAssetId?: string | null;
}

export interface FilmSequenceShotDto {
  id: string;
  orderIndex: number;
  outputClipId: string;
  shotCode?: string | null;
  directorNote?: string | null;
  trimStartSec: number;
  trimEndSec: number;
  holdDurationSec: number;
  clip?: {
    id: string;
    mediaType?: 'Image' | 'Video' | 'Audio';
    prompt: string;
    seed?: number;
    durationMs: number;
    width: number;
    height: number;
    status: string;
    upscaleStatus?: 'None' | 'Queued' | 'Running' | 'Ready' | 'Failed';
    upscaledWidth?: number | null;
    upscaledHeight?: number | null;
    videoUrl: string;
    mediaUrl?: string;
    posterUrl: string;
  } | null;
}

export interface FilmSequenceSummary {
  id: string;
  projectId: string;
  sceneBoardId?: string | null;
  sceneTitle?: string | null;
  sceneNumber?: string | null;
  title: string;
  outputProfile: string;
  scaleMode: 'FitLetterbox' | 'FillCrop';
  targetFps: number;
  burnInSlate: boolean;
  preferUpscaled: boolean;
  status: 'Draft' | 'Assembling' | 'Ready' | 'Failed';
  actualDurationSec?: number | null;
  errorMessage?: string | null;
  shotCount: number;
  plannedDurationSec: number;
  videoUrl?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface FilmSequenceDetail {
  id: string;
  projectId: string;
  sceneBoardId?: string | null;
  sceneBoard?: { id: string; sceneNumber: string; title: string } | null;
  title: string;
  outputProfile: string;
  scaleMode: 'FitLetterbox' | 'FillCrop';
  targetFps: number;
  burnInSlate: boolean;
  preferUpscaled: boolean;
  status: 'Draft' | 'Assembling' | 'Ready' | 'Failed';
  actualDurationSec?: number | null;
  errorMessage?: string | null;
  plannedDurationSec: number;
  videoUrl?: string | null;
  otioUrl: string;
  edlUrl: string;
  shotListUrl: string;
  createdAt: string;
  updatedAt: string;
  shots: FilmSequenceShotDto[];
}

export interface FilmSequenceProfile {
  id: string;
  displayName: string;
  width: number;
  height: number;
  fps: number;
}

export interface PresetExportDto {
  packVersion: number;
  presets: PromptPreset[];
}

// ============================================================
// Pipeline Node Editor Models (Lockstep with Phase N1 Backend)
// ============================================================

export type PipelineScope = 'Generic' | 'Film' | 'Reels';
export type PipelineRunMode = 'Full' | 'FromNode' | 'ToNode';
export type PipelineRunStatus = 'Queued' | 'Running' | 'Paused' | 'Completed' | 'Failed' | 'Cancelled';
export type PipelineNodeStatus =
  | 'Pending'
  | 'Queued'
  | 'Running'
  | 'Cached'
  | 'Succeeded'
  | 'Failed'
  | 'Blocked'
  | 'Skipped'
  | 'Bypassed';

export interface PipelineViewportDto {
  x: number;
  y: number;
  zoom: number;
}

export interface PipelineNodePositionDto {
  x: number;
  y: number;
}

export interface PipelineNodeDto {
  id: string;
  type: string;
  label: string;
  position: PipelineNodePositionDto;
  bypass: boolean;
  templateId?: string | null;
  templateKey?: string | null;
  templateSha256?: string | null;
  params: Record<string, unknown>;
}

export interface PipelineEdgeDto {
  id: string;
  sourceNodeId: string;
  sourcePort: string;
  targetNodeId: string;
  targetPort: string;
}

export interface PipelineGraphJson {
  schemaVersion: number;
  viewport: PipelineViewportDto;
  nodes: PipelineNodeDto[];
  edges: PipelineEdgeDto[];
}

export interface PipelineDiagnosticDto {
  code: string;
  severity: 'error' | 'warning';
  message: string;
  nodeId?: string | null;
  edgeId?: string | null;
  portName?: string | null;
  suggestedTemplateId?: string | null;
}

export interface PipelineValidationResult {
  isValid: boolean;
  topologicalOrder: string[];
  cyclicNodeIds: string[];
  errors: PipelineDiagnosticDto[];
  warnings: PipelineDiagnosticDto[];
}

export interface PipelineGraphSummary {
  id: string;
  projectId: string;
  name: string;
  description?: string | null;
  scope: PipelineScope;
  sceneBoardId?: string | null;
  materialKitId?: string | null;
  reelDraftId?: string | null;
  filmSequenceId?: string | null;
  isStarterPreset: boolean;
  schemaVersion: number;
  nodeCount: number;
  edgeCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface PipelineGraphDetail {
  id: string;
  projectId: string;
  name: string;
  description?: string | null;
  scope: PipelineScope;
  sceneBoardId?: string | null;
  materialKitId?: string | null;
  reelDraftId?: string | null;
  filmSequenceId?: string | null;
  isStarterPreset: boolean;
  schemaVersion: number;
  graph: PipelineGraphJson;
  createdAt: string;
  updatedAt: string;
}

export interface CreatePipelineRequest {
  name: string;
  description?: string | null;
  scope?: PipelineScope;
  projectId?: string | null;
  sceneBoardId?: string | null;
  materialKitId?: string | null;
  reelDraftId?: string | null;
  filmSequenceId?: string | null;
  isStarterPreset?: boolean;
  graph?: PipelineGraphJson | null;
}

export interface UpdatePipelineRequest {
  name: string;
  description?: string | null;
  scope?: PipelineScope | null;
  sceneBoardId?: string | null;
  materialKitId?: string | null;
  reelDraftId?: string | null;
  filmSequenceId?: string | null;
  graph?: PipelineGraphJson | null;
}

export interface ImportPipelineRequest {
  name: string;
  description?: string | null;
  scope?: PipelineScope;
  projectId?: string | null;
  sceneBoardId?: string | null;
  materialKitId?: string | null;
  graph?: PipelineGraphJson | null;
}

export interface PipelineExportDto {
  format: string;
  schemaVersion: number;
  name: string;
  description?: string | null;
  scope: PipelineScope;
  exportedAt: string;
  graph: PipelineGraphJson;
}

export interface PipelineStarterDto {
  key: string;
  name: string;
  description: string;
  scope: PipelineScope;
  graph: PipelineGraphJson;
}

export interface StartPipelineRunRequest {
  mode?: PipelineRunMode;
  targetNodeId?: string | null;
  bypassCache?: boolean;
}

export interface ResumePipelineRunRequest {
  retryFailedQueueJobs?: boolean;
  bypassCacheFromNode?: boolean;
}

export interface PipelineNodeRunDto {
  id: string;
  nodeId: string;
  nodeType: string;
  templateId?: string | null;
  templateSha256?: string | null;
  inputHash: string;
  status: PipelineNodeStatus;
  jobId?: string | null;
  outputAssetId?: string | null;
  outputClipId?: string | null;
  previewUrl?: string | null;
  progressPct: number;
  errorMessage?: string | null;
  startedAt?: string | null;
  completedAt?: string | null;
}

export interface PipelineRunSummaryDto {
  id: string;
  pipelineGraphId: string;
  projectId: string;
  batchId?: string | null;
  mode: PipelineRunMode;
  targetNodeId?: string | null;
  status: PipelineRunStatus;
  errorSummary?: string | null;
  startedAt: string;
  completedAt?: string | null;
  createdAt: string;
}

export interface PipelineRunDto {
  id: string;
  pipelineGraphId: string;
  projectId: string;
  batchId?: string | null;
  mode: PipelineRunMode;
  targetNodeId?: string | null;
  status: PipelineRunStatus;
  graphSnapshot: PipelineGraphJson;
  errorSummary?: string | null;
  startedAt: string;
  completedAt?: string | null;
  createdAt: string;
  nodeRuns: PipelineNodeRunDto[];
}

export interface PipelineRunChangedEvent {
  seq: number;
  runId: string;
  pipelineGraphId: string;
  status: PipelineRunStatus;
  errorSummary?: string | null;
}

export interface PipelineNodeChangedEvent {
  seq: number;
  runId: string;
  nodeId: string;
  status: PipelineNodeStatus;
  progressPct?: number | null;
  jobId?: string | null;
  outputAssetId?: string | null;
  outputClipId?: string | null;
  previewUrl?: string | null;
  error?: string | null;
}
