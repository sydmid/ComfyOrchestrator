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
