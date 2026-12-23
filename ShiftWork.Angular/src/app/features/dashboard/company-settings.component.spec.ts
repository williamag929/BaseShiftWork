import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideMockStore } from '@ngrx/store/testing';
import { of, throwError } from 'rxjs';
import { CompanySettingsComponent } from './company-settings.component';
import { CompanySettingsService } from 'src/app/core/services/company-settings.service';
import { SettingsHelperService } from 'src/app/core/services/settings-helper.service';
import { KioskService } from '../kiosk/core/services/kiosk.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';

// Each of these is read by the API or by a screen. Add a field here only together with the code that uses it.
const WORKING = [
  'defaultTimeZone', 'defaultLanguage', 'firstDayOfWeek',
  'weeklyOvertimeThreshold', 'dailyOvertimeThreshold', 'payrollPeriod', 'payPeriodStart',
  'autoApproveShifts', 'allowEmployeeShiftSwaps', 'maximumConsecutiveWorkDays', 'minimumHoursBetweenShifts', 'maximumDailyHours', 'maximumWeeklyHours', 'allowOverlappingShifts',
  'gracePeriodLateClockIn', 'autoClockOutAfter', 'autoDeductBreakMinutes',
  'pushNotificationsEnabled', 'emailNotificationsEnabled', 'notifyOnShiftAssignment', 'notifyOnShiftChanges', 'notifyOnTimeOffApproval', 'clockReminderMinutes',
  'kioskPinLength', 'showEmployeePhotosOnKiosk', 'kioskTimeout', 'kioskAdminPassword',
];

describe('CompanySettingsComponent', () => {
  let fixture: ComponentFixture<CompanySettingsComponent>;
  let api: jasmine.SpyObj<CompanySettingsService>;
  let helper: jasmine.SpyObj<SettingsHelperService>;

  beforeEach(() => {
    api = jasmine.createSpyObj('CompanySettingsService', ['getSettings', 'updateSettings']);
    api.getSettings.and.returnValue(of({ companyId: 'c1', defaultLanguage: 'fr', payrollPeriod: 'BiWeekly', minimumHourlyRate: 17 } as any));
    api.updateSettings.and.returnValue(of({} as any));
    helper = jasmine.createSpyObj('SettingsHelperService', ['clearCache']);
    TestBed.configureTestingModule({
      imports: [CompanySettingsComponent],
      providers: [
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'c1' } }] }),
        { provide: CompanySettingsService, useValue: api },
        { provide: SettingsHelperService, useValue: helper },
        { provide: KioskService, useValue: { getManagementQuestions: () => of([]) } },
      ],
    });
    fixture = TestBed.createComponent(CompanySettingsComponent);
    fixture.detectChanges();
  });

  it('shows only settings that do something', () => {
    const el = fixture.nativeElement as HTMLElement;
    const shown = Array.from(el.querySelectorAll<HTMLButtonElement>('.tab')).flatMap(tab => {
      tab.click();
      fixture.detectChanges();
      return Array.from(el.querySelectorAll('.settings-section input[id], .settings-section select[id]')).map(i => i.id);
    });
    expect(shown.sort()).toEqual([...WORKING].sort());
  });

  it('keeps the stored values it no longer shows, and other screens read the new ones', () => {
    fixture.componentInstance.saveSettings();
    expect(api.updateSettings).toHaveBeenCalledWith('c1', jasmine.objectContaining({ minimumHourlyRate: 17, defaultLanguage: 'en' }));
    expect(helper.clearCache).toHaveBeenCalled();
  });

  const openKioskTab = () => {
    fixture.componentInstance.setActiveTab('kiosk');
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  it('warns that the tablet menu cannot be opened until a password is set', () => {
    expect(openKioskTab().querySelector('#kioskAdminPasswordMissing')).not.toBeNull();
  });

  it('forgets the typed password and the warning once it is saved', () => {
    api.updateSettings.and.returnValue(of({ kioskAdminPasswordSet: true } as any));
    fixture.componentInstance.settings!.kioskAdminPassword = 'blue-door-42';
    fixture.componentInstance.saveSettings();
    expect(fixture.componentInstance.settings!.kioskAdminPassword).toBeFalsy();
    expect(openKioskTab().querySelector('#kioskAdminPasswordMissing')).toBeNull();
  });

  it('says why a password was not accepted', () => {
    const snack = spyOn((fixture.componentInstance as any).snackBar, 'open');
    api.updateSettings.and.returnValue(throwError(() => ({ error: { code: 'kiosk_admin_password_weak' } })));
    fixture.componentInstance.saveSettings();
    expect(snack.calls.mostRecent().args[0]).toContain('at least 6 characters');
  });

  it('saves a changed question under its own number', () => {
    const questions = TestBed.inject(KioskService) as any;
    questions.updateQuestion = jasmine.createSpy('updateQuestion').and.returnValue(of({ questionId: 7, questionText: 'Hurt?' }));
    const c = fixture.componentInstance;
    c.kioskQuestions = [{ questionId: 8, questionText: 'Break?' }, { questionId: 7, questionText: 'Hurt today?' }] as any;
    c.openEditQuestionForm(c.kioskQuestions[1]);
    c.questionForm.questionText = 'Hurt?';

    c.saveQuestion();

    expect(questions.updateQuestion.calls.mostRecent().args[1]).toBe(7);
    expect(c.kioskQuestions.map(q => q.questionText)).toEqual(['Break?', 'Hurt?']);
  });

  it('does not save a choice question with fewer than two different options, and says why', () => {
    const questions = TestBed.inject(KioskService) as any;
    questions.createQuestion = jasmine.createSpy('createQuestion').and.returnValue(of({}));
    const el = openKioskTab();
    const c = fixture.componentInstance;
    c.openNewQuestionForm();
    c.questionForm.questionText = 'Which one?';
    c.questionForm.questionType = 'multiple_choice';
    c.questionOptionsText = 'Ladder\n Ladder \n';

    c.saveQuestion();
    fixture.detectChanges();

    expect(questions.createQuestion).not.toHaveBeenCalled();
    expect(el.querySelector('#questionError')!.textContent).toContain('at least two different options');
  });

  it('names the question types and buttons for people and screen readers', () => {
    const el = openKioskTab();
    fixture.componentInstance.kioskQuestions = [{ questionId: 1, questionText: 'Hurt?', questionType: 'yes_no', isActive: true }] as any;
    fixture.detectChanges();

    expect(el.querySelector('.question-meta')!.textContent).toContain('Yes / No');
    expect(Array.from(el.querySelectorAll('.question-actions button')).map(b => b.getAttribute('aria-label')))
      .toEqual(['Edit question: Hurt?', 'Delete question: Hurt?']);
  });
});
