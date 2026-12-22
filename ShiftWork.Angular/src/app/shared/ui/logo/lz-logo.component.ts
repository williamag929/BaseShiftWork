import { Component, Input, booleanAttribute } from '@angular/core';

/** The folded roof metal L. Its colors are the same in every theme. */
@Component({
  selector: 'lz-logo',
  standalone: true,
  template: `
    <svg viewBox="0 0 64 64" [attr.width]="size" [attr.height]="size" aria-hidden="true" class="block shrink-0">
      <path d="M12 6h15v32.5L12 53.5z" [attr.fill]="onDark ? '#CFE6DC' : '#12463F'" />
      <path d="M15 58h41V43H30z" [attr.fill]="onDark ? '#E79A6B' : '#A8481F'" />
    </svg>
  `,
})
export class LzLogoComponent {
  @Input() size = 32;
  @Input({ transform: booleanAttribute }) onDark = false;
}
