import { Component, inject, signal } from '@angular/core';
import { ApiService } from '../../core/api.service';
import { Job } from '../../core/models';

// FR-JOB-02, FR-JOB-03: job list with per-document results, PR links, and cancel while queued or generating.
@Component({
  selector: 'app-jobs',
  templateUrl: './jobs.component.html',
})
export class JobsComponent {
  private readonly api = inject(ApiService);

  protected readonly jobs = signal<Job[]>([]);
  protected readonly message = signal<string | null>(null);

  constructor() {
    this.refresh();
  }

  protected refresh(): void {
    this.api.listJobs().subscribe({
      next: (rows) => this.jobs.set([...rows].reverse()),
      error: () => this.message.set('Could not load jobs.'),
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
}
