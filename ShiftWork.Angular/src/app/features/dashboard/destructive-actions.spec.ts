import { of } from 'rxjs';
import { ManageCompaniesComponent } from '../general/manage-companies/manage-companies.component';
import { OnboardingComponent } from '../onboarding/onboarding.component';
import { CrewsComponent } from './crews/crews.component';
import { ScheduleGridComponent } from './schedule-grid/schedule-grid.component';

describe('what cannot be undone runs only on yes, and once', () => {
  const confirms = (yes: boolean) => ({ ask: jasmine.createSpy('ask').and.returnValue(of(yes)) });

  it('deletes a shift', () => {
    for (const yes of [false, true]) {
      const deleteSchedule = jasmine.createSpy('deleteSchedule');
      const grid = { activeCompany: { companyId: 'c1' }, confirms: confirms(yes), deleteSchedule };
      ScheduleGridComponent.prototype.onDeleteSchedule.call(grid as any, 7);
      expect(grid.confirms.ask).toHaveBeenCalledOnceWith(jasmine.objectContaining({ danger: true, confirm: 'Delete shift' }));
      expect(deleteSchedule.calls.allArgs()).toEqual(yes ? [['c1', 7]] : []);
    }
  });

  it('voids the shifts that were selected when it asked', () => {
    for (const yes of [false, true]) {
      const sendVoid = jasmine.createSpy('sendVoid');
      const grid = { selectedShifts: new Set(['1-100', '2-200']), confirms: confirms(yes), sendVoid };
      ScheduleGridComponent.prototype.voidSelectedShifts.call(grid as any);
      expect(sendVoid.calls.allArgs()).toEqual(yes ? [[['1-100', '2-200']]] : []);
      expect(grid.selectedShifts.size).toBe(2);
    }
  });

  it('deletes a company', () => {
    for (const yes of [false, true]) {
      const removeCompany = jasmine.createSpy('removeCompany');
      ManageCompaniesComponent.prototype.deleteCompany.call({ confirms: confirms(yes), removeCompany } as any, { companyId: 'c1', name: 'Obra' } as any);
      expect(removeCompany).toHaveBeenCalledTimes(yes ? 1 : 0);
    }
  });

  it('removes the demo data', () => {
    for (const yes of [false, true]) {
      const removeSandboxData = jasmine.createSpy('removeSandboxData');
      OnboardingComponent.prototype.deleteSandboxData.call({ confirms: confirms(yes), removeSandboxData } as any);
      expect(removeSandboxData).toHaveBeenCalledTimes(yes ? 1 : 0);
    }
  });

  it('deletes a crew', () => {
    for (const yes of [false, true]) {
      const removeCrew = jasmine.createSpy('removeCrew');
      const crews = { confirms: confirms(yes), removeCrew };
      CrewsComponent.prototype.deleteCrew.call(crews as any, { crewId: 3, name: 'Norte' } as any);
      expect(removeCrew).toHaveBeenCalledTimes(yes ? 1 : 0);
    }
  });
});
