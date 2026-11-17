import { TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { ApiService } from './api.service';

// SPEC 11: the client calls the documented /api/v1 paths.
describe('ApiService', () => {
  let service: ApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('posts a job to /api/v1/jobs', () => {
    service.createJob({
      itemIds: ['login.md'],
      forceRegenerate: false,
      granularity: 'PerRequirementHeading',
      templateVersion: '1.0',
      destination: 'Local',
    }).subscribe();

    const req = http.expectOne('/api/v1/jobs');
    expect(req.request.method).toBe('POST');
    req.flush({ id: 'abc', status: 'Queued' });
  });

  it('cancels a job through the cancel path', () => {
    service.cancelJob('abc').subscribe();

    const req = http.expectOne('/api/v1/jobs/abc/cancel');
    expect(req.request.method).toBe('POST');
    req.flush({});
  });
});
