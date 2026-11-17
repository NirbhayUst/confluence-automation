import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CreateJobRequest, Job, SettingsDto, SourceItem, SourceRoot } from './models';

// The only HTTP client in the app (SPEC 8.7). Paths are relative and go through the dev proxy.
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1';

  listSources(): Observable<SourceRoot[]> {
    return this.http.get<SourceRoot[]>(`${this.base}/sources`);
  }

  listItems(sourceId: string): Observable<SourceItem[]> {
    return this.http.get<SourceItem[]>(`${this.base}/sources/${encodeURIComponent(sourceId)}/items`);
  }

  createJob(request: CreateJobRequest): Observable<{ id: string; status: string }> {
    return this.http.post<{ id: string; status: string }>(`${this.base}/jobs`, request);
  }

  listJobs(): Observable<Job[]> {
    return this.http.get<Job[]>(`${this.base}/jobs`);
  }

  cancelJob(id: string): Observable<Job> {
    return this.http.post<Job>(`${this.base}/jobs/${encodeURIComponent(id)}/cancel`, {});
  }

  getSettings(): Observable<SettingsDto> {
    return this.http.get<SettingsDto>(`${this.base}/settings`);
  }

  saveSettings(settings: Omit<SettingsDto, 'anthropicApiKeyConfigured' | 'gitHubTokenConfigured'>): Observable<SettingsDto> {
    return this.http.put<SettingsDto>(`${this.base}/settings`, settings);
  }
}
