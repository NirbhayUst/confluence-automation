import { Routes } from '@angular/router';
import { SourcesComponent } from './features/sources/sources.component';
import { JobsComponent } from './features/jobs/jobs.component';
import { SettingsComponent } from './features/settings/settings.component';

export const routes: Routes = [
  { path: '', redirectTo: 'sources', pathMatch: 'full' },
  { path: 'sources', component: SourcesComponent },
  { path: 'jobs', component: JobsComponent },
  { path: 'settings', component: SettingsComponent },
];
