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

// FR-SRC-10: a page in an allowed Confluence space. summaryUrl is the full URL the summary endpoint takes.
export interface ConfluencePage {
  pageId: string;
  title: string;
  lastModified: string;
  summaryUrl: string;
}

// The summary written for one page, without its front matter.
export interface SummaryDocument {
  title: string;
  sourceLocation: string;
  generatedBy: string;
  updatedAt: string;
  markdown: string;
}

export interface ConfluenceSpaces {
  host: string;
  spaces: string[];
}

// "Generate from all three": one row per generator (Superpowers, SpecKit, Claude), in this order.
export interface RequirementDocGeneratorProgress {
  generator: string;
  state: 'Waiting' | 'Running' | 'Saved' | 'Failed';
  path?: string | null;
  reason?: string | null;
}

export interface RequirementDocRunStatus {
  status: 'Running' | 'Finished' | 'Failed';
  reason?: string | null;
  generators: RequirementDocGeneratorProgress[];
}

export interface SummaryResult {
  id: string;
  status: string;
  reason?: string;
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
