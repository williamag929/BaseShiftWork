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
  'gracePeriodLateClockIn', 'autoClockOutAfter', 'autoDeductBreakMinutes', 'autoDeductBreakOnceADay', 'autoDeductBreakMinHours', 'autoDeductBreakFrom',
  'paidVacation', 'paidSick', 'paidPTO', 'paidPersonal',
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

  describe('the automatic break and paid time off', () => {
    const rule = { from: null, earliest: '2027-01-04', suggested: '2027-01-18', today: { minutes: 30, onceADay: false, minHours: 0 } };
    const text = () => (fixture.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
    const tab = async (name: string) => { fixture.componentInstance.setActiveTab(name); fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges(); };

    beforeEach(() => {
      api.getSettings.and.returnValue(of({
        companyId: 'c1', autoDeductBreakMinutes: 30, autoDeductBreakOnceADay: false, autoDeductBreakMinHours: 0, breakRule: rule, paidTimeOffTypes: ['Vacation', 'PTO'],
      } as any));
      fixture = TestBed.createComponent(CompanySettingsComponent);
      fixture.detectChanges();
    });

    it('shows what a long and a short day come to with these values', async () => {
      await tab('clock-inout');
      expect(text()).toContain('A shift of 8 h counts 7.5 h; one of 5 h counts 4.5 h.');

      Object.assign(fixture.componentInstance.settings!, { autoDeductBreakOnceADay: true, autoDeductBreakMinHours: 6 });
      fixture.detectChanges();

      expect(text()).toContain('A day of 8 h counts 7.5 h; one of 6 h 20 min counts 6 h; one of 5 h counts 5 h.');

      fixture.componentInstance.settings!.autoDeductBreakMinutes = 15;
      fixture.detectChanges();

      expect(text()).toContain('one of 6 h 20 min counts 6 h 5 min;');
    });

    it('says from which day a change applies, and sends a day only when one was chosen', async () => {
      await tab('clock-inout');
      const day = () => (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('#autoDeductBreakFrom')!;
      expect(text()).toContain('Applies to all days.');

      fixture.componentInstance.settings!.autoDeductBreakMinutes = 45;
      fixture.detectChanges();
      await fixture.whenStable();

      expect([day().value, day().min]).toEqual(['2027-01-18', '2027-01-04']);
      expect(text()).toContain('Days before that keep the rule they had.');
      fixture.componentInstance.saveSettings();
      expect(api.updateSettings.calls.mostRecent().args[1].autoDeductBreakFrom).toBeFalsy();

      day().value = '2027-01-11';
      day().dispatchEvent(new Event('input'));
      fixture.componentInstance.saveSettings();
      expect(api.updateSettings.calls.mostRecent().args[1].autoDeductBreakFrom).toBe('2027-01-11');
    });

    it('says which day is the first one allowed when the chosen one is too early', () => {
      const snack = spyOn((fixture.componentInstance as any).snackBar, 'open');
      api.updateSettings.and.returnValue(throwError(() => ({ error: { code: 'break_rule_too_early', earliest: '2027-01-09' } })));

      fixture.componentInstance.saveSettings();

      expect(snack.calls.mostRecent().args[0]).toContain('Jan 9, 2027');
    });

    it('sends nothing of the break when another setting is saved, so a newer rule is not undone', async () => {
      await tab('hours');
      fixture.componentInstance.saveSettings();

      const sent = api.updateSettings.calls.mostRecent().args[1];
      expect(Object.keys(sent).filter(k => k.startsWith('autoDeductBreak') && (sent as any)[k] != null)).toEqual([]);
    });

    it('sends only the part of the break that was changed', () => {
      fixture.componentInstance.settings!.autoDeductBreakMinutes = 45;
      fixture.componentInstance.saveSettings();

      const sent = api.updateSettings.calls.mostRecent().args[1];
      expect([sent.autoDeductBreakMinutes, sent.autoDeductBreakOnceADay, sent.autoDeductBreakMinHours]).toEqual([45, undefined, undefined]);
    });

    it('marks which time off types are paid', async () => {
      await tab('hours');
      const box = (id: string) => (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('#' + id)!;
      expect(['paidVacation', 'paidSick', 'paidPTO', 'paidPersonal'].map(id => box(id).checked)).toEqual([true, false, true, false]);

      box('paidSick').click();
      box('paidPTO').click();
      fixture.componentInstance.saveSettings();

      expect(api.updateSettings.calls.mostRecent().args[1].paidTimeOffTypes).toEqual(['Vacation', 'Sick']);
    });
  });
});
