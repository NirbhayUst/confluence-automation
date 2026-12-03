import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { ConfluencePage, RequirementDocRunStatus, SourceItem, SummaryDocument } from '../../core/models';

// FR-SRC-01, FR-SRC-02, FR-SRC-04: list the documents in the first allowed root and start a job for the selection.
// FR-SRC-10: also list the pages of the allowed Confluence spaces, each with a Summarise action and a dialog for the result.
@Component({
  selector: 'app-sources',
  imports: [FormsModule, DatePipe],
  templateUrl: './sources.component.html',
  styles: [`
    .summary-backdrop { position: fixed; inset: 0; background: rgba(0, 0, 0, 0.45); z-index: 10; }
    .summary-dialog {
      position: fixed; z-index: 11; top: 5vh; left: 50%; transform: translateX(-50%);
      width: min(760px, 92vw); max-height: 90vh; overflow: auto;
      background: var(--surface, #fff); color: var(--text, #111);
      border-radius: 8px; padding: 1.25rem 1.5rem; box-shadow: 0 10px 30px rgba(0, 0, 0, 0.3);
    }
    .summary-head { display: flex; align-items: center; justify-content: space-between; gap: 1rem; }
    .summary-head h2 { margin: 0; }
    .summary-text { white-space: pre-wrap; word-break: break-word; font-family: inherit; font-size: 0.95rem; line-height: 1.5; }
  `],
})
export class SourcesComponent {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly loading = signal(true);
  protected readonly items = signal<SourceItem[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly message = signal<{ kind: 'bad' | 'info'; text: string } | null>(null);
  protected readonly submitting = signal(false);
  protected readonly filter = signal('');
  protected destination: 'Local' | 'Brain' = 'Local';

  // Confluence section. It stays hidden when no space is configured or the server is not reachable.
  protected readonly confluenceSpaces = signal<string[]>([]);
  protected readonly confluenceSpace = signal('');
  protected readonly confluencePages = signal<ConfluencePage[]>([]);
  protected readonly confluenceLoading = signal(false);
  protected readonly summarising = signal<ReadonlySet<string>>(new Set());
  protected readonly dialog = signal<SummaryDocument | null>(null);
  // "Generate from all three": the page being generated and the last result shown for it.
  protected readonly generatingAll = signal<ReadonlySet<string>>(new Set());
  protected readonly docRunResult = signal<{ title: string; run: RequirementDocRunStatus } | null>(null);

  protected readonly visible = computed(() => {
    const q = this.filter().trim().toLowerCase();
    return q ? this.items().filter((i) => i.relativePath.toLowerCase().includes(q)) : this.items();
  });

  protected readonly selectableVisible = computed(() => this.visible().filter((i) => !i.skipReason));
  protected readonly allVisibleSelected = computed(() => {
    const rows = this.selectableVisible();
    return rows.length > 0 && rows.every((i) => this.selected().has(i.sourceId));
  });
  protected readonly selectedCount = computed(() => this.selected().size);

  constructor() {
    this.api.confluenceSpaces().subscribe({
      next: (c) => {
        this.confluenceSpaces.set(c.spaces);
        if (c.spaces.length > 0) {
          this.chooseSpace(c.spaces[0]);
        }
      },
      error: () => this.confluenceSpaces.set([]),
    });

    this.api.listItems('root-0').subscribe({
      next: (rows) => {
        this.items.set(rows);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.message.set({ kind: 'bad', text: 'Could not list documents. Check the allowed root in settings.' });
      },
    });
  }

  protected chooseSpace(space: string): void {
    this.confluenceSpace.set(space);
    this.confluencePages.set([]);
    this.confluenceLoading.set(true);
    this.api.confluencePages(space).subscribe({
      next: (pages) => {
        this.confluencePages.set(pages);
        this.confluenceLoading.set(false);
      },
      error: (e) => {
        this.confluenceLoading.set(false);
        this.message.set({ kind: 'bad', text: e.error?.detail ?? 'Could not list Confluence pages.' });
      },
    });
  }

  // FR-SRC-10: the summary is written and recorded as a job. Summaries can take a minute or two.
  protected summarise(page: ConfluencePage): void {
    this.summarising.update((s) => new Set(s).add(page.pageId));
    this.api.summarisePage(page.summaryUrl).subscribe({
      next: (r) => {
        this.finishSummary(page, { kind: 'info', text: `Summary of "${page.title}" written (${r.status}). It is listed under Jobs.` });
        this.openSummary(page);
      },
      error: (e) => this.finishSummary(page, {
        kind: 'bad',
        text: e.error?.reason ?? e.error?.detail ?? `The summary of "${page.title}" could not be created.`,
      }),
    });
  }

  // "Generate from all three": one click starts three headless runs on the server and polls until they finish.
  protected generateAll(page: ConfluencePage): void {
    this.generatingAll.update((s) => new Set(s).add(page.pageId));
    this.docRunResult.set(null);
    this.api.startRequirementDocs(page.summaryUrl).subscribe({
      next: ({ runId }) => this.pollDocRun(page, runId),
      error: (e) => this.finishGenerateAll(page, {
        kind: 'bad',
        text: e.error?.detail ?? `The documents for "${page.title}" could not be started.`,
      }),
    });
  }

  // Each poll shows the state of the three generators as it stands, so the table fills in while the runs go on.
  private pollDocRun(page: ConfluencePage, runId: string): void {
    this.api.getRequirementDocRun(runId).subscribe({
      next: (run) => {
        this.docRunResult.set({ title: page.title, run });
        if (run.status === 'Running') {
          setTimeout(() => this.pollDocRun(page, runId), 5000);
          return;
        }
        const saved = run.generators.filter((g) => g.state === 'Saved').length;
        this.finishGenerateAll(page, {
          kind: saved > 0 ? 'info' : 'bad',
          text: `Generated ${saved} of 3 documents for "${page.title}".`,
        });
      },
      error: (e) => this.finishGenerateAll(page, {
        kind: 'bad',
        text: e.error?.detail ?? `The status of "${page.title}" could not be read.`,
      }),
    });
  }

  private finishGenerateAll(page: ConfluencePage, message: { kind: 'bad' | 'info'; text: string }): void {
    this.generatingAll.update((s) => {
      const next = new Set(s);
      next.delete(page.pageId);
      return next;
    });
    this.message.set(message);
  }

  protected closeDocRun(): void {
    this.docRunResult.set(null);
  }

  protected closeDialog(): void {
    this.dialog.set(null);
  }

  private openSummary(page: ConfluencePage): void {
    this.api.getSummary(page.pageId).subscribe({
      next: (summary) => this.dialog.set(summary),
      error: (e) => this.message.set({ kind: 'bad', text: e.error?.detail ?? 'The summary was written but could not be shown.' }),
    });
  }

  private finishSummary(page: ConfluencePage, message: { kind: 'bad' | 'info'; text: string }): void {
    this.summarising.update((s) => {
      const next = new Set(s);
      next.delete(page.pageId);
      return next;
    });
    this.message.set(message);
  }

  protected toggle(sourceId: string, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) {
      next.add(sourceId);
    } else {
      next.delete(sourceId);
    }
    this.selected.set(next);
  }

  protected toggleAllVisible(checked: boolean): void {
    const next = new Set(this.selected());
    for (const item of this.selectableVisible()) {
      if (checked) {
        next.add(item.sourceId);
      } else {
        next.delete(item.sourceId);
      }
    }
    this.selected.set(next);
  }

  protected clearSelection(): void {
    this.selected.set(new Set());
  }

  protected dismiss(): void {
    this.message.set(null);
  }

  protected run(): void {
    const itemIds = [...this.selected()];
    if (itemIds.length === 0) {
      this.message.set({ kind: 'info', text: 'Select at least one document to generate user stories.' });
      return;
    }
    this.submitting.set(true);
    this.api
      .createJob({
        itemIds,
        forceRegenerate: false,
        granularity: 'PerRequirementHeading',
        templateVersion: '1.0',
        destination: this.destination,
      })
      .subscribe({
        next: () => this.router.navigateByUrl('/jobs'),
        error: (e) => {
          this.submitting.set(false);
          this.message.set({ kind: 'bad', text: e.error?.detail ?? 'The job could not be started.' });
        },
      });
  }
}
