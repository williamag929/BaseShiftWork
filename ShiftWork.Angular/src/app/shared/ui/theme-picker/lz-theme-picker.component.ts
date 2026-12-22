import { AsyncPipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { THEMES, ThemeService } from 'src/app/core/services/theme.service';

@Component({
  selector: 'lz-theme-picker',
  standalone: true,
  imports: [AsyncPipe],
  template: `
    <fieldset class="m-0 border-0 px-4 py-3">
      <legend class="m-0 p-0 text-[13px] font-medium text-ink-soft" i18n="@@theme.title">Colors</legend>
      <div class="mt-2 grid grid-cols-2 gap-2">
        @for (t of themes; track t.id) {
          <label class="relative flex min-h-12 cursor-pointer items-center gap-2 rounded-control border px-3 text-[14px] text-ink has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-link"
            [class.border-ink]="(service.theme$ | async) === t.id" [class.bg-neutral-bg]="(service.theme$ | async) === t.id"
            [class.border-line-strong]="(service.theme$ | async) !== t.id">
            <input type="radio" name="lz-theme" class="absolute inset-0 m-0 cursor-pointer opacity-0" [value]="t.id"
              [checked]="(service.theme$ | async) === t.id" (change)="service.choose(t.id)">
            <span aria-hidden="true" class="size-5 shrink-0 rounded-full" [style.background]="'linear-gradient(90deg, ' + t.menu + ' 50%, ' + t.accent + ' 50%)'"></span>
            {{ t.name }}
          </label>
        }
      </div>
    </fieldset>
  `,
})
export class LzThemePickerComponent {
  readonly service = inject(ThemeService);
  readonly themes = THEMES;
}
