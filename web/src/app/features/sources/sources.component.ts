import { Component, inject, signal } from '@angular/core';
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

  protected readonly items = signal<SourceItem[]>([]);
  protected readonly selected = signal<Set<string>>(new Set());
  protected readonly message = signal<string | null>(null);
  protected destination: 'Local' | 'Brain' = 'Local';

  constructor() {
    this.api.listItems('root-0').subscribe({
      next: (rows) => this.items.set(rows),
      error: () => this.message.set('Could not list documents. Check the allowed root in settings.'),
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

  protected run(): void {
    const itemIds = [...this.selected()];
    if (itemIds.length === 0) {
      this.message.set('Select at least one document.');
      return;
    }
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
        error: (e) => this.message.set(e.error?.detail ?? 'The job could not be started.'),
      });
  }
}
