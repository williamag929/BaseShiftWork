import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { ToastrService } from 'ngx-toastr';
import { BehaviorSubject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { UserClaims } from '../models/user-claims.model';
import { PermissionService } from './permission.service';

export type ThemeId = 'patina' | 'blue' | 'vest' | 'moss';

/** Menu and accent color of each theme, for its sample. The colors themselves live in styles/tokens.css. */
export const THEMES: readonly { id: ThemeId; name: string; menu: string; accent: string }[] = [
  { id: 'patina', name: $localize`:@@theme.patina:Patina`, menu: '#12322D', accent: '#D27C48' },
  { id: 'blue', name: $localize`:@@theme.blue:Blue`, menu: '#0F1B2D', accent: '#F5A524' },
  { id: 'vest', name: $localize`:@@theme.vest:Safety vest`, menu: '#1D2023', accent: '#DDF032' },
  { id: 'moss', name: $localize`:@@theme.moss:Moss`, menu: '#26331F', accent: '#C9B2E8' },
];

const KEY = 'lz.theme';
const known = (value: unknown): ThemeId => THEMES.find((t) => t.id === value)?.id ?? 'patina';

function paint(theme: ThemeId): void {
  const root = document.documentElement;
  if (theme === 'patina') root.removeAttribute('data-theme');
  else root.setAttribute('data-theme', theme);
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', THEMES.find((t) => t.id === theme)!.menu);
}

/** The value of a color token right now, for what can't use CSS: charts and maps. */
export const themeColor = (token: string): string => getComputedStyle(document.documentElement).getPropertyValue(`--lz-${token}`).trim();

/** Runs before Angular starts, so the page doesn't open in one color and change to another. */
export function applyStoredTheme(): void {
  let stored: string | null = null;
  try { stored = localStorage.getItem(KEY); } catch { /* storage unavailable: the default is fine */ }
  paint(known(stored));
}

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly subject = new BehaviorSubject<ThemeId>(known(document.documentElement.getAttribute('data-theme')));
  readonly theme$ = this.subject.asObservable();
  private companyId: string | null = null;

  constructor(private http: HttpClient, private toastr: ToastrService, permissions: PermissionService) {
    permissions.permissions$.subscribe((claims: UserClaims | null) => {
      this.companyId = claims?.companyId ?? null;
      if (claims) this.apply(known(claims.theme));
    });
  }

  choose(theme: ThemeId): void {
    const before = this.subject.value;
    this.apply(theme);
    if (!this.companyId) return;
    this.http.put(`${environment.apiUrl}/companies/${this.companyId}/users/me/theme`, { theme }).subscribe({
      error: () => {
        if (this.subject.value === theme) this.apply(before);
        this.toastr.error($localize`:@@theme.not_saved:Your colors were not saved. Try again.`);
      },
    });
  }

  /** Shared screens, like the kiosk, always look the same. */
  showDefault(): void { paint('patina'); }
  showChosen(): void { paint(this.subject.value); }

  private apply(theme: ThemeId): void {
    paint(theme);
    try { localStorage.setItem(KEY, theme); } catch { /* it still comes from the server next time */ }
    if (this.subject.value !== theme) this.subject.next(theme);
  }
}
