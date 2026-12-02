import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Asset,
  ClipsResponse,
  OutputClip,
  QueueJob,
  QueueResponse,
  ServerStatus,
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
  getTemplates(activeOnly = false): Observable<WorkflowTemplate[]> {
    const params = activeOnly ? new HttpParams().set('activeOnly', 'true') : undefined;
    return this.http.get<WorkflowTemplate[]>('/api/templates', { params });
  }

  validateTemplate(workflowJson: string, descriptorJson: string): Observable<{ isValid: boolean; errors: string[]; warnings: string[] }> {
    return this.http.post<{ isValid: boolean; errors: string[]; warnings: string[] }>('/api/templates/validate', {
      workflowJson,
      descriptorJson,
    });
  }

  importTemplate(workflowJson: string, descriptorJson: string, activate = true): Observable<WorkflowTemplate> {
    return this.http.post<WorkflowTemplate>('/api/templates/import', {
      workflowJson,
      descriptorJson,
      activate,
    });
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

  checkTemplateServer(id: string): Observable<{ compatible: boolean; missingClasses: string[] }> {
    return this.http.post<{ compatible: boolean; missingClasses: string[] }>(`/api/templates/${id}/check-server`, {});
  }

  // Assets
  getAssets(mediaType?: string, q?: string): Observable<{ items: Asset[]; nextCursor?: string }> {
    let params = new HttpParams();
    if (mediaType) params = params.set('mediaType', mediaType);
    if (q) params = params.set('q', q);
    return this.http.get<{ items: Asset[]; nextCursor?: string }>('/api/assets', { params });
  }

  uploadAsset(file: File): Observable<Asset> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<Asset>('/api/assets', form);
  }

  deleteAsset(id: string): Observable<void> {
    return this.http.delete<void>(`/api/assets/${id}`);
  }

  // Jobs & Batches
  createJob(templateId: string, params: Record<string, unknown>, assets?: Record<string, string[]>): Observable<QueueJob> {
    return this.http.post<QueueJob>('/api/jobs', { templateId, params, assets });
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

  deleteJob(id: string): Observable<void> {
    return this.http.delete<void>(`/api/jobs/${id}`);
  }

  // Clips
  getClips(opts: { status?: string; tag?: string; collection?: string; q?: string; sort?: string; cursor?: string; limit?: number } = {}): Observable<ClipsResponse> {
    let params = new HttpParams();
    if (opts.status) params = params.set('status', opts.status);
    if (opts.tag) params = params.set('tag', opts.tag);
    if (opts.collection) params = params.set('collection', opts.collection);
    if (opts.q) params = params.set('q', opts.q);
    if (opts.sort) params = params.set('sort', opts.sort);
    if (opts.cursor) params = params.set('cursor', opts.cursor);
    if (opts.limit) params = params.set('limit', String(opts.limit));
    return this.http.get<ClipsResponse>('/api/clips', { params });
  }

  getClipDetail(id: string): Observable<{ clip: OutputClip; children: { id: string; seed?: number; posterUrl: string }[] }> {
    return this.http.get<{ clip: OutputClip; children: { id: string; seed?: number; posterUrl: string }[] }>(`/api/clips/${id}`);
  }

  patchClip(id: string, body: { status?: string; note?: string; publishedUrl?: string; tags?: string[] }): Observable<OutputClip> {
    return this.http.patch<OutputClip>(`/api/clips/${id}`, body);
  }

  bulkClips(body: { ids: string[]; status?: string; addTag?: string; collectionId?: string }): Observable<{ updated: number }> {
    return this.http.post<{ updated: number }>('/api/clips/bulk', body);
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
}
