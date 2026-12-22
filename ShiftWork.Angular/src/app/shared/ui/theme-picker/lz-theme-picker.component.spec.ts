import { TestBed } from '@angular/core/testing';
import { BehaviorSubject } from 'rxjs';
import { ThemeId, ThemeService } from 'src/app/core/services/theme.service';
import { LzThemePickerComponent } from './lz-theme-picker.component';

it('LzThemePicker shows the four themes, marks the one in use and changes with one click', () => {
  const theme$ = new BehaviorSubject<ThemeId>('blue');
  const service = { theme$, choose: jasmine.createSpy('choose') };
  TestBed.configureTestingModule({ imports: [LzThemePickerComponent], providers: [{ provide: ThemeService, useValue: service }] });
  const fixture = TestBed.createComponent(LzThemePickerComponent);
  fixture.detectChanges();
  const radios = Array.from<HTMLInputElement>(fixture.nativeElement.querySelectorAll('input[type=radio]'));
  expect(radios.length).toBe(4);
  expect(radios.filter((r) => r.checked).map((r) => r.value)).toEqual(['blue']);
  radios.find((r) => r.value === 'vest')!.click();
  expect(service.choose).toHaveBeenCalledOnceWith('vest');
});
