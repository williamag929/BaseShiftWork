import { Location } from '@angular/common';
import { Injectable } from '@angular/core';

/** Opens one of our addresses with a full page load: nothing of whoever was signed in stays in memory. */
@Injectable({ providedIn: 'root' })
export class PageService {
  constructor(private location: Location) {}

  open(path: string): void { window.location.assign(this.location.prepareExternalUrl(path)); }
}
