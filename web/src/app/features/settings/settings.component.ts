import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { SettingsDto } from '../../core/models';

// FR-CFG-01, FR-CFG-02: edit the settings the API accepts. Secret status is shown as yes or no, never as a value.
@Component({
  selector: 'app-settings',
  imports: [ReactiveFormsModule],
  templateUrl: './settings.component.html',
})
export class SettingsComponent {
  private readonly api = inject(ApiService);
  private readonly fb = inject(FormBuilder);

  protected readonly status = signal<string | null>(null);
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
    this.api.getSettings().subscribe((s: SettingsDto) => {
      this.form.patchValue(s);
      this.secrets.set({ anthropic: s.anthropicApiKeyConfigured, github: s.gitHubTokenConfigured });
    });
  }

  protected save(): void {
    if (this.form.invalid) {
      this.status.set('Check the highlighted fields.');
      return;
    }
    this.api.saveSettings(this.form.getRawValue()).subscribe({
      next: () => this.status.set('Saved for this session. Settings are not written to disk yet.'),
      error: (e) => this.status.set(e.error?.detail ?? 'Settings could not be saved.'),
    });
  }
}
