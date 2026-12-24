import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter, Route, Router } from '@angular/router';
import { AppRoutingModule } from 'src/app/app-routing.module';
import { DeleteAccountInfoComponent } from './delete-account-info.component';

describe('DeleteAccountInfoComponent', () => {
  const render = (done?: string) => {
    TestBed.configureTestingModule({
      imports: [DeleteAccountInfoComponent],
      providers: [provideRouter([]), { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: new Map(done ? [['done', done]] : []) } } }],
    });
    const fixture = TestBed.createComponent(DeleteAccountInfoComponent);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  it('says how to delete, what is erased and what stays', () => {
    const page = render();
    expect(page.textContent).toContain('How to delete your account');
    expect(page.textContent).toContain('What is erased');
    expect(page.textContent).toContain('What stays with your company');
    expect(page.querySelector('a[href="/account/delete"]')).not.toBeNull();
  });

  it('says it is done after deleting', () => {
    expect(render('1').textContent).toContain('Your account was deleted.');
  });

  it('is open to anyone', () => {
    TestBed.configureTestingModule({ imports: [AppRoutingModule] });
    const route = TestBed.inject(Router).config.find((r: Route) => r.path === 'delete-account')!;
    expect(route).toBeDefined();
    expect(route.canActivate).toBeUndefined();
  });
});
