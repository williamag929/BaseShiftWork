import { Injectable } from '@angular/core';
import { BehaviorSubject, Observable, tap } from 'rxjs';
import { CompanySettingsService } from './company-settings.service';
import { CompanySettings } from '../models/company-settings.model';

@Injectable({
  providedIn: 'root'
})
export class SettingsHelperService {
  private settingsCache = new Map<string, CompanySettings>();
  private settingsSubject$ = new BehaviorSubject<CompanySettings | null>(null);
  
  public settings$ = this.settingsSubject$.asObservable();

  constructor(private companySettingsService: CompanySettingsService) {}

  /**
   * Load settings for a company (uses cache if available)
   */
  loadSettings(companyId: string, forceRefresh = false): Observable<CompanySettings> {
    if (!forceRefresh && this.settingsCache.has(companyId)) {
      const cached = this.settingsCache.get(companyId)!;
      this.settingsSubject$.next(cached);
      return new Observable(observer => {
        observer.next(cached);
        observer.complete();
      });
    }

    return this.companySettingsService.getSettings(companyId).pipe(
      tap(settings => {
        this.settingsCache.set(companyId, settings);
        this.settingsSubject$.next(settings);
      })
    );
  }

  /**
   * Get cached settings synchronously
   */
  getCachedSettings(companyId: string): CompanySettings | null {
    return this.settingsCache.get(companyId) || null;
  }

  /**
   * Clear cache (useful after settings update)
   */
  clearCache(companyId?: string): void {
    if (companyId) {
      this.settingsCache.delete(companyId);
    } else {
      this.settingsCache.clear();
    }
    this.settingsSubject$.next(null);
  }

  getKioskPinLength(settings: CompanySettings): number {
    return settings.kioskPinLength || 4;
  }

  getKioskTimeout(settings: CompanySettings): number {
    return (settings.kioskTimeout || 30) * 1000; // Convert to milliseconds
  }

  shouldShowEmployeePhotos(settings: CompanySettings): boolean {
    return settings.showEmployeePhotosOnKiosk;
  }

  getFirstDayOfWeek(settings: CompanySettings): 0 | 1 {
    return settings.firstDayOfWeek === 'Monday' ? 1 : 0;
  }
}
