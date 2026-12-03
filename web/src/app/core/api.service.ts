import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ConfluencePage, ConfluenceSpaces, CreateJobRequest, Job, RequirementDocRunStatus, SettingsDto, SourceItem, SourceRoot, SummaryDocument, SummaryResult } from './models';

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

  confluenceSpaces(): Observable<ConfluenceSpaces> {
    return this.http.get<ConfluenceSpaces>(`${this.base}/confluence/spaces`);
  }

  confluencePages(space: string): Observable<ConfluencePage[]> {
    return this.http.get<ConfluencePage[]>(`${this.base}/confluence/pages`, { params: { space } });
  }

  // FR-SRC-10: the summary written for a page. 404 until one exists.
  getSummary(pageId: string): Observable<SummaryDocument> {
    return this.http.get<SummaryDocument>(`${this.base}/summaries`, { params: { pageId } });
  }

  // FR-SRC-10: a 422 means the summary was not written; its body carries the reason.
  summarisePage(pageUrl: string): Observable<SummaryResult> {
    return this.http.post<SummaryResult>(`${this.base}/summaries`, { pageUrl });
  }

  // "Generate from all three": starts three headless runs for one page. Returns the run id to poll.
  startRequirementDocs(pageUrl: string): Observable<{ runId: string }> {
    return this.http.post<{ runId: string }>(`${this.base}/requirement-docs`, { pageUrl });
  }

  getRequirementDocRun(runId: string): Observable<RequirementDocRunStatus> {
    return this.http.get<RequirementDocRunStatus>(`${this.base}/requirement-docs/${encodeURIComponent(runId)}`);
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
