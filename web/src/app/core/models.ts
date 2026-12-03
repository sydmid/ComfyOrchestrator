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
  ui?: {
    group?: string;
    order?: number;
    multiline?: boolean;
    unit?: string;
  };
}

export interface WorkflowTemplate {
  id: string;
  key: string;
  version: number;
  kind: 't2v' | 'i2v' | 'r2v' | 'other';
  displayName: string;
  isActive: boolean;
  notes?: string;
  createdAt: string;
  descriptor: {
    schemaVersion: number;
    key: string;
    kind: string;
    displayName?: string;
    bindings: DescriptorBinding[];
  };
  warnings?: string[];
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
  origin: string;
  derivedFromClipId?: string;
  label?: string;
  materialKitId?: string | null;
  suggestedArchetype?: ShotArchetype | null;
  isReusableMotionRef?: boolean;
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
}

export interface QueueResponse {
  paused: boolean;
  pausedReason?: string;
  items: QueueJob[];
}

export interface OutputClip {
  id: string;
  jobId: string;
  jobRunId: string;
  projectId: string;
  status: 'Inbox' | 'Starred' | 'Approved' | 'Published' | 'Archived';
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
  upscaleStatus?: 'None' | 'Queued' | 'Running' | 'Ready' | 'Failed';
  upscaledWidth?: number | null;
  upscaledHeight?: number | null;
  ingestedAt: string;
  videoUrl: string;
  posterUrl: string;
  tags: string[];
}

export interface ClipsResponse {
  items: OutputClip[];
  nextCursor?: string;
  statusCounts: Record<string, number>;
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
}

export interface StudioAlertEvent {
  seq: number;
  level: string;
  code: string;
  message: string;
}

export type ShotArchetype =
  | 'HookMacro'
  | 'HeroLuxury'
  | 'PovDemo'
  | 'EdgeStrength'
  | 'SwatchGrid'
  | 'AmbientCloser'
  | 'DramaticReveal'
  | 'TortureTest'
  | 'MaterialCompare'
  | 'BeforeAfterSpace'
  | 'HandPickSwatch'
  | 'DetailInstall';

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

export type MaterialCategory =
  | 'Glass'
  | 'StoneAndMarble'
  | 'WoodAndFluted'
  | 'WallPanel'
  | 'Flooring'
  | 'MetalAndHardware'
  | 'FabricAndAcoustic'
  | 'Other';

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
