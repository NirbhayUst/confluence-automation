import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { SettingsDto } from '../../core/models';

// FR-CFG-01, FR-CFG-02: edit the settings the API accepts. Secret status is shown as set or not set, never as a value.
@Component({
  selector: 'app-settings',
  imports: [ReactiveFormsModule],
  templateUrl: './settings.component.html',
})
export class SettingsComponent {
  private readonly api = inject(ApiService);
  private readonly fb = inject(FormBuilder);

  protected readonly loading = signal(true);
  protected readonly status = signal<{ kind: 'ok' | 'bad'; text: string } | null>(null);
  protected readonly saving = signal(false);
  protected readonly secrets = signal<{ anthropic: boolean; github: boolean } | null>(null);

  protected readonly form = this.fb.nonNullable.group({
    outputRoot: ['brain', Validators.required],
    area: ['general', [Validators.required, Validators.pattern('^[a-z0-9]+(-[a-z0-9]+)*$')]],
    model: ['claude-sonnet-5-5', Validators.required],
    tokenBudgetChars: [60000, [Validators.required, Validators.min(1000), Validators.max(200000)]],
    destination: ['Local', Validators.required],
    gitHubBranch: ['main', Validators.required],
  });

  constructor() {
    this.api.getSettings().subscribe({
      next: (s: SettingsDto) => {
        this.form.reset(this.toFormValue(s));
        this.secrets.set({ anthropic: s.anthropicApiKeyConfigured, github: s.gitHubTokenConfigured });
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.status.set({ kind: 'bad', text: 'Could not load settings from the API.' });
      },
    });
  }

  protected showError(name: string): boolean {
    const control = this.form.get(name);
    return !!control && control.invalid && (control.dirty || control.touched);
  }

  protected reset(): void {
    this.status.set(null);
    this.api.getSettings().subscribe((s) => this.form.reset(this.toFormValue(s)));
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.status.set({ kind: 'bad', text: 'Check the highlighted fields.' });
      return;
    }
    this.saving.set(true);
    this.api.saveSettings(this.form.getRawValue()).subscribe({
      next: () => {
        this.saving.set(false);
        this.form.markAsPristine();
        this.status.set({ kind: 'ok', text: 'Saved for this session. Settings are not written to disk yet.' });
      },
      error: (e) => {
        this.saving.set(false);
        this.status.set({ kind: 'bad', text: e.error?.detail ?? 'Settings could not be saved.' });
      },
    });
  }

  private toFormValue(s: SettingsDto) {
    return {
      outputRoot: s.outputRoot,
      area: s.area,
      model: s.model,
      tokenBudgetChars: s.tokenBudgetChars,
      destination: s.destination,
      gitHubBranch: s.gitHubBranch,
    };
  }
}
