import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ToastrService } from 'ngx-toastr';
import { BehaviorSubject } from 'rxjs';
import { PermissionService } from './permission.service';
import { applyStoredTheme, THEMES, ThemeService } from './theme.service';

describe('ThemeService', () => {
  const root = document.documentElement;
  let claims$: BehaviorSubject<any>;
  let http: HttpTestingController;
  let toastr: jasmine.SpyObj<ToastrService>;
  const onScreen = () => root.getAttribute('data-theme') ?? 'patina';

  beforeEach(() => {
    localStorage.removeItem('lz.theme');
    root.removeAttribute('data-theme');
    claims$ = new BehaviorSubject<any>(null);
    toastr = jasmine.createSpyObj('ToastrService', ['error']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(),
        { provide: PermissionService, useValue: { permissions$: claims$ } },
        { provide: ToastrService, useValue: toastr },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => { http.verify(); root.removeAttribute('data-theme'); localStorage.removeItem('lz.theme'); });

  it('applies the choice at once and saves it for that person', () => {
    const service = TestBed.inject(ThemeService);
    claims$.next({ companyId: 'co-1', theme: null });
    service.choose('moss');
    expect(onScreen()).toBe('moss');
    const request = http.expectOne((r) => r.url.endsWith('/companies/co-1/users/me/theme'));
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ theme: 'moss' });
    request.flush(null);
    root.removeAttribute('data-theme');
    applyStoredTheme();
    expect(onScreen()).toBe('moss');
  });

  it('follows the person, not the browser', () => {
    localStorage.setItem('lz.theme', 'vest');
    applyStoredTheme();
    TestBed.inject(ThemeService);
    expect(onScreen()).toBe('vest');
    claims$.next({ companyId: 'co-1', theme: null });
    expect(onScreen()).toBe('patina');
    claims$.next({ companyId: 'co-1', theme: 'blue' });
    expect(onScreen()).toBe('blue');
  });

  it('shows Patina for a theme it does not know', () => {
    localStorage.setItem('lz.theme', 'x" onload="');
    applyStoredTheme();
    expect(onScreen()).toBe('patina');
  });

  it('goes back and says so when it could not be saved', () => {
    const service = TestBed.inject(ThemeService);
    claims$.next({ companyId: 'co-1', theme: 'blue' });
    service.choose('vest');
    http.expectOne((r) => r.url.endsWith('/me/theme')).flush('', { status: 500, statusText: 'x' });
    expect(onScreen()).toBe('blue');
    expect(toastr.error).toHaveBeenCalled();
  });

  it('a shared screen looks the same for everyone, and the choice comes back afterwards', () => {
    const service = TestBed.inject(ThemeService);
    claims$.next({ companyId: 'co-1', theme: 'vest' });
    service.showDefault();
    expect(onScreen()).toBe('patina');
    service.showChosen();
    expect(onScreen()).toBe('vest');
  });

  describe('every theme', () => {
    const luminance = (hex: string) => {
      const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((c) => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
      return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    };
    const token = (name: string) => getComputedStyle(root).getPropertyValue(`--lz-${name}`).trim();
    const contrast = (a: string, b: string) => {
      const [x, y] = [luminance(token(a)), luminance(token(b))].sort((m, n) => n - m);
      return (x + 0.05) / (y + 0.05);
    };
    const read: [string, string][] = [
      ['ink', 'canvas'], ['ink-soft', 'canvas'], ['ink-soft', 'neutral-bg'], ['ink-muted', 'paper'], ['link', 'canvas'], ['link', 'neutral-bg'], ['link', 'paper'],
      ['paper', 'navy-900'], ['paper', 'navy-800'], ['rail-text', 'navy-900'], ['rail-label', 'navy-900'], ['paper', 'navy-700'], ['paper', 'link'],
      ['success-ink', 'success-bg'], ['danger-ink', 'danger-bg'], ['amber-ink', 'draft-bg-1'], ['info-ink', 'info-bg'], ['ink', 'shift-bg'], ['ink', 'timeoff-bg'],
      ['paper', 'success'], ['paper', 'danger'], ['paper', 'draft-border'],
    ];
    THEMES.forEach(({ id }) => {
      it(`${id}: text can be read`, () => {
        if (id !== 'patina') root.setAttribute('data-theme', id);
        read.forEach(([text, back]) => expect(contrast(text, back)).withContext(`${id}: ${text} on ${back}`).toBeGreaterThanOrEqual(4.5));
        expect(contrast('accent', 'navy-700')).withContext(`${id}: menu icon`).toBeGreaterThanOrEqual(3);
      });
    });

    it('states mean the same in all of them', () => {
      const states = ['draft-border', 'success', 'danger', 'info-ink', 'timeoff-bg', 'amber'];
      const inPatina = states.map(token);
      THEMES.filter((t) => t.id !== 'patina').forEach(({ id }) => {
        root.setAttribute('data-theme', id);
        expect(states.map(token)).toEqual(inPatina);
      });
    });
  });
});
