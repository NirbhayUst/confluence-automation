import { DatePipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { Job } from '../../core/models';

type Filter = 'all' | 'active' | 'published' | 'failed' | 'cancelled';

const IN_FLIGHT = ['Queued', 'Parsing', 'Generating', 'Publishing'];
const REFRESH_MS = 5000;

// FR-JOB-02, FR-JOB-03: job list with per-document results, PR links, and cancel while queued or generating.
// While any job is still running the list refreshes itself every few seconds.
@Component({
  selector: 'app-jobs',
  imports: [FormsModule, DatePipe],
  templateUrl: './jobs.component.html',
})
export class JobsComponent {
  private readonly api = inject(ApiService);

  protected readonly jobs = signal<Job[]>([]);
  protected readonly loading = signal(true);
  protected readonly refreshing = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly filter = signal<Filter>('all');

  protected readonly counts = computed(() => {
    const all = this.jobs();
    return {
      active: all.filter((j) => IN_FLIGHT.includes(j.status)).length,
      published: all.filter((j) => j.status === 'Published').length,
      failed: all.filter((j) => j.status === 'Failed').length,
      total: all.length,
    };
  });

  protected readonly visible = computed(() => {
    const f = this.filter();
    return this.jobs().filter((j) => {
      switch (f) {
        case 'active': return IN_FLIGHT.includes(j.status);
        case 'published': return j.status === 'Published';
        case 'failed': return j.status === 'Failed';
        case 'cancelled': return j.status === 'Cancelled';
        default: return true;
      }
    });
  });

  constructor() {
    this.refresh();
    const timer = setInterval(() => {
      if (this.counts().active > 0) {
        this.refresh();
      }
    }, REFRESH_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected refresh(): void {
    this.refreshing.set(true);
    this.api.listJobs().subscribe({
      next: (rows) => {
        this.jobs.set([...rows].reverse());
        this.loading.set(false);
        this.refreshing.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.refreshing.set(false);
        this.message.set('Could not load jobs.');
      },
    });
  }

  protected cancel(id: string): void {
    this.api.cancelJob(id).subscribe({
      next: () => this.refresh(),
      error: (e) => this.message.set(e.error?.detail ?? 'The job could not be cancelled.'),
    });
  }

  protected canCancel(job: Job): boolean {
    return job.status === 'Queued' || job.status === 'Generating';
  }

  protected isActive(job: Job): boolean {
    return IN_FLIGHT.includes(job.status);
  }

  // Maps a job status to a badge colour. Unknown statuses fall back to neutral.
  protected statusClass(status: string): string {
    switch (status) {
      case 'Published': return 'badge-ok';
      case 'Failed': return 'badge-bad';
      case 'Cancelled': return 'badge-muted';
      case 'Queued': return 'badge-muted';
      case 'Publishing': return 'badge-info';
      default: return 'badge-info';
    }
  }

  protected resultClass(result: string): string {
    switch (result) {
      case 'Generated': return 'badge-ok';
      case 'Cached': return 'badge-info';
      case 'Blocked': return 'badge-bad';
      case 'Failed': return 'badge-bad';
      default: return 'badge-muted';
    }
  }

  protected dismiss(): void {
    this.message.set(null);
  }
}
