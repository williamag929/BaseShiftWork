import { Directive, OnDestroy, OnInit, TemplateRef, ViewContainerRef } from '@angular/core';
import { Subscription } from 'rxjs';
import { PermissionService } from '../services/permission.service';

/** Leaves out what a member limited to some sites would be refused: `*appEverySite`. */
@Directive({ selector: '[appEverySite]', standalone: true })
export class EverySiteDirective implements OnInit, OnDestroy {
  private subscription = new Subscription();

  constructor(private template: TemplateRef<unknown>, private view: ViewContainerRef, private permissions: PermissionService) {}

  ngOnInit(): void {
    this.update();
    this.subscription = this.permissions.permissions$.subscribe(() => this.update());
  }

  ngOnDestroy(): void {
    this.subscription.unsubscribe();
  }

  private update(): void {
    if (this.permissions.limited) this.view.clear();
    else if (!this.view.length) this.view.createEmbeddedView(this.template);
  }
}
