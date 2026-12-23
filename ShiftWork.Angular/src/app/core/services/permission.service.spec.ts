import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from 'src/environments/environment';
import { PermissionService } from './permission.service';

describe('PermissionService and a role limited to some sites', () => {
  const base = `${environment.apiUrl}/companies/co/users/me`;
  const held = ['schedules.create', 'locations.create', 'people.create', 'roles.read', 'timeoff-requests.approve'];

  function load(limited: boolean) {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const service = TestBed.inject(PermissionService);
    service.loadUserClaims('co').subscribe();
    const http = TestBed.inject(HttpTestingController);
    http.expectOne(`${base}/claims`).flush({ permissions: held, roles: [], permissionsVersion: 1 });
    http.expectOne(`${base}/sites`).flush({ limited, siteIds: [], askNames: [] });
    return service;
  }

  it('does not count what the server refuses to a limited member', () => {
    const service = load(true);
    expect(held.filter(p => service.hasPermission(p))).toEqual(['schedules.create', 'timeoff-requests.approve']);
  });

  it('leaves everybody else as they were', () => {
    const service = load(false);
    expect(held.filter(p => service.hasPermission(p))).toEqual(held);
  });
});
