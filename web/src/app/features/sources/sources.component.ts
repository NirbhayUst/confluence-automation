import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { SourceItem } from '../../core/models';

// FR-SRC-01, FR-SRC-02, FR-SRC-04: list the documents in the first allowed root and start a job for the selection.
@Component({
  selector: 'app-sources',
  imports: [FormsModule],
  templateUrl: './sources.component.html',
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
