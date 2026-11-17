// SPEC 11: shapes returned by the /api/v1 endpoints.
export interface SourceRoot {
  id: string;
  kind: string;
  name: string;
  enabled: boolean;
}

export interface SourceItem {
  sourceId: string;
  relativePath: string;
  sizeBytes: number;
  lastModified: string;
  type: string;
  skipReason: string | null;
}

export interface JobItem {
  sourceId: string;
  result: 'Generated' | 'Cached' | 'Blocked' | 'Failed';
  errorMessage: string | null;
}

export interface Job {
  id: string;
  status: string;
  destination: string;
  area: string;
  model: string;
  templateVersion: string;
  granularity: string;
  createdAt: string;
  finishedAt: string | null;
  failureReason: string | null;
  items: JobItem[];
  pullRequestUrls: string[];
  tokensIn: number;
  tokensOut: number;
}

export interface CreateJobRequest {
  itemIds: string[];
  forceRegenerate: boolean;
  granularity: string;
  templateVersion: string;
  destination: 'Local' | 'Brain';
}

export interface SettingsDto {
  outputRoot: string;
  area: string;
  model: string;
  tokenBudgetChars: number;
  destination: string;
  gitHubBranch: string;
  anthropicApiKeyConfigured: boolean;
  gitHubTokenConfigured: boolean;
}
