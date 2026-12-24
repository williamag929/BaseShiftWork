import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { Component, inject, LOCALE_ID, OnDestroy, OnInit } from '@angular/core';
import { CommonModule, formatDate, formatNumber } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { Store } from '@ngrx/store';
import { Observable, Subject, of } from 'rxjs';
import { catchError, delay, retry, switchMap, takeUntil, tap } from 'rxjs/operators';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { Company } from 'src/app/core/models/company.model';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { CompanySettingsService } from 'src/app/core/services/company-settings.service';
import { SettingsHelperService } from 'src/app/core/services/settings-helper.service';
import { BreakRule, CompanySettings } from 'src/app/core/models/company-settings.model';
import { TIMEZONES } from 'src/app/core/data/timezones';
import { Timezone } from 'src/app/core/models/timezone.model';
import { KioskService } from '../kiosk/core/services/kiosk.service';
import { KioskQuestion, CreateKioskQuestionDto } from '../kiosk/core/models/kiosk-question.model';

@Component({
  selector: 'app-company-settings',
  standalone: true,
  imports: [CommonModule, FormsModule, MatSnackBarModule],
  templateUrl: './company-settings.component.html',
  styleUrls: ['./company-settings.component.css']
})
export class CompanySettingsComponent implements OnInit, OnDestroy {
  private readonly confirms = inject(ConfirmService);
  settings: CompanySettings | null = null;
  loading = false;
  saving = false;
  activeCompany: any;
  activeTab: string = 'time-regional';
  timezones: Timezone[] = TIMEZONES;
  company$: Observable<Company | null>;
  companyId: string | null = null;
  private destroy$ = new Subject<void>();
  private readonly locale = inject(LOCALE_ID);
  private readonly route = inject(ActivatedRoute, { optional: true });
  private loadedRule = '';

  readonly timeOffTypes = [
    { value: 'Vacation', label: $localize`:@@payroll.type_vacation:Vacation` },
    { value: 'Sick', label: $localize`:@@payroll.type_sick:Sick` },
    { value: 'PTO', label: $localize`:@@payroll.type_pto:Paid time off` },
    { value: 'Personal', label: $localize`:@@payroll.type_personal:Personal` },
  ];

  // ── Kiosk question management ────────────────────────────────────────────────
  kioskQuestions: KioskQuestion[] = [];
  kioskQuestionsLoading = false;
  showQuestionForm = false;
  editingQuestion: KioskQuestion | null = null;
  questionForm: CreateKioskQuestionDto = this.blankQuestionForm();
  savingQuestion = false;
  questionOptionsText = '';
  questionError = '';

  constructor(
    private settingsService: CompanySettingsService,
    private settingsHelper: SettingsHelperService,
    private kioskService: KioskService,
    private store: Store<AppState>,
    private snackBar: MatSnackBar
  ) {
    this.company$ = this.store.select(selectActiveCompany);


    this.company$.subscribe((company: any) => {
      if (company) {
        this.activeCompany = company;
      }
    });

  }

  ngOnInit(): void {
    // The payroll export links straight to the tab with the setting it talks about.
    this.activeTab = this.route?.snapshot?.queryParamMap.get('tab') || this.activeTab;
    this.company$
      .pipe(
        takeUntil(this.destroy$),
        tap(() => {
          this.loading = true;
        }),
        switchMap(company => {
          if (!company || !company.companyId) {
            this.companyId = null;
            this.settings = null;
            this.loading = false;
            return of(null);
          }
          this.companyId = company.companyId;
          return this.settingsService.getSettings(company.companyId).pipe(
            retry({
              count: 1,
              delay: (error, retryCount) => {
                // If 404 on first attempt, backend is creating defaults - retry once after 500ms
                if (error.status === 404 && retryCount === 1) {
                  console.log('Settings not found, retrying after backend initialization...');
                  return of(error).pipe(delay(500));
                }
                throw error;
              }
            }),
            catchError(err => {
              if (err.status === 404) {
                console.error('Settings still not found after retry:', err);
                this.snackBar.open($localize`:@@settings.error_load:The settings couldn't be loaded. Try again.`, $localize`:@@settings.close:Close`, { duration: 5000 });
              } else {
                console.error('Failed to load settings:', err);
                this.snackBar.open($localize`:@@settings.error_load:The settings couldn't be loaded. Try again.`, $localize`:@@settings.close:Close`, { duration: 3000 });
              }
              this.loading = false;
              return of(null);
            })
          );
        })
      )
      .subscribe(settings => {
        if (settings) {
          // French, German and Portuguese were offered once, but everything was sent in English.
          this.settings = { ...settings, defaultLanguage: settings.defaultLanguage === 'es' ? 'es' : 'en' };
          this.loadedRule = this.ruleKey();
        }
        this.loading = false;
      });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  saveSettings(): void {
    if (!this.companyId || !this.settings) return;

    this.saving = true;
    this.settingsService.updateSettings(this.companyId, this.toSave()).subscribe({
      next: (saved) => {
        if (this.settings) {
          this.settings.kioskAdminPassword = undefined;
          this.settings.kioskAdminPasswordSet = saved.kioskAdminPasswordSet;
          this.settings.breakRule = saved.breakRule ?? this.settings.breakRule;
          this.settings.autoDeductBreakFrom = null;
          // What is stored now, which another screen may have changed since this one was opened.
          this.settings.autoDeductBreakMinutes = saved.autoDeductBreakMinutes ?? this.settings.autoDeductBreakMinutes;
          this.settings.autoDeductBreakOnceADay = saved.autoDeductBreakOnceADay ?? this.settings.autoDeductBreakOnceADay;
          this.settings.autoDeductBreakMinHours = saved.autoDeductBreakMinHours ?? this.settings.autoDeductBreakMinHours;
          this.loadedRule = this.ruleKey();
        }
        this.settingsHelper.clearCache();
        this.snackBar.open($localize`:@@settings.saved:Settings saved`, $localize`:@@settings.close:Close`, { duration: 3000 });
        this.saving = false;
      },
      error: (error) => {
        console.error('Failed to save settings:', error);
        const message = error.error?.code === 'kiosk_admin_password_weak'
          ? $localize`:@@settings.kiosk_admin_weak:Use at least 6 characters for the kiosk password, and not a common one.`
          : error.error?.code === 'break_rule_too_early'
            ? $localize`:@@settings.break_too_early:Days already worked or approved keep their break rule. Choose ${formatDate(error.error.earliest, 'mediumDate', this.locale)}:date: or later.`
            : $localize`:@@settings.error_save:The settings weren't saved. Try again.`;
        this.snackBar.open(message, $localize`:@@settings.close:Close`, { duration: 5000 });
        this.saving = false;
      }
    });
  }

  // ── The automatic break and paid time off ────────────────────────────────────

  /** Only the parts of the break changed here: an old copy sent back would undo a newer rule. */
  private toSave(): CompanySettings {
    const sent: Partial<CompanySettings> = { ...this.settings! };
    const loaded: BreakRule = JSON.parse(this.loadedRule || '{}');
    if (this.rule.minutes === loaded.minutes) delete sent.autoDeductBreakMinutes;
    if (this.rule.onceADay === loaded.onceADay) delete sent.autoDeductBreakOnceADay;
    if (this.rule.minHours === loaded.minHours) delete sent.autoDeductBreakMinHours;
    return sent as CompanySettings;
  }

  private get rule(): BreakRule {
    const s = this.settings!;
    return { minutes: Number(s.autoDeductBreakMinutes) || 0, onceADay: !!s.autoDeductBreakOnceADay, minHours: Number(s.autoDeductBreakMinHours) || 0 };
  }

  private ruleKey(): string {
    return JSON.stringify(this.rule);
  }

  get ruleChanged(): boolean {
    return this.ruleKey() !== this.loadedRule;
  }

  /** The first day the rule on screen applies to; empty when it always has. */
  get breakFrom(): string {
    const s = this.settings!;
    return s.autoDeductBreakFrom ?? (this.ruleChanged ? s.breakRule?.suggested : s.breakRule?.from) ?? '';
  }

  get breakExample(): string {
    return this.example(this.rule);
  }

  /** While a change is still to come, what applies meanwhile. */
  get breakToday(): string | null {
    const today = this.settings?.breakRule?.today;
    return today && !this.ruleChanged && JSON.stringify(today) !== this.ruleKey() ? this.example(today) : null;
  }

  private example(rule: BreakRule): string {
    const { minutes, onceADay, minHours } = rule;
    const long = minHours >= 8 ? Math.floor(minHours) + 1 : 8;
    // A short one that the minimum leaves alone, when there is a minimum.
    const short = minHours > 0 && minHours < 5 ? minHours : 5;
    const hours = (value: number) => formatNumber(value, this.locale, '1.0-2');
    // What the rule takes from a length, as the server counts it: never below the minimum.
    const counted = (length: number) => {
      const off = Math.max(0, minHours > 0 ? Math.min(minutes, length - Math.ceil(minHours * 60)) : Math.min(minutes, length));
      return length - off;
    };
    const decimal = (value: number) => hours(value / 60);
    const [longHours, longCounted, shortHours, shortCounted] = [decimal(long * 60), decimal(counted(long * 60)), decimal(short * 60), decimal(counted(short * 60))];
    if (!(minHours > 0)) {
      return onceADay
        ? $localize`:@@settings.break_example_day:A day of ${longHours}:long: h counts ${longCounted}:longCounted: h; one of ${shortHours}:short: h counts ${shortCounted}:shortCounted: h.`
        : $localize`:@@settings.break_example_shift:A shift of ${longHours}:long: h counts ${longCounted}:longCounted: h; one of ${shortHours}:short: h counts ${shortCounted}:shortCounted: h.`;
    }
    // Just over the minimum, where only part of the break comes off.
    const over = Math.ceil(minHours * 60) + 20;
    const clock = (total: number) => total % 60 ? `${Math.floor(total / 60)} h ${total % 60} min` : `${total / 60} h`;
    const [middle, middleCounted] = [clock(over), clock(counted(over))];
    return onceADay
      ? $localize`:@@settings.break_example_day_limit:A day of ${longHours}:long: h counts ${longCounted}:longCounted: h; one of ${middle}:middle: counts ${middleCounted}:middleCounted:; one of ${shortHours}:short: h counts ${shortCounted}:shortCounted: h.`
      : $localize`:@@settings.break_example_shift_limit:A shift of ${longHours}:long: h counts ${longCounted}:longCounted: h; one of ${middle}:middle: counts ${middleCounted}:middleCounted:; one of ${shortHours}:short: h counts ${shortCounted}:shortCounted: h.`;
  }

  isPaid(type: string): boolean {
    return !!this.settings?.paidTimeOffTypes?.includes(type);
  }

  setPaid(type: string, paid: boolean): void {
    this.settings!.paidTimeOffTypes = this.timeOffTypes.map(t => t.value).filter(v => v === type ? paid : this.isPaid(v));
  }

  setActiveTab(tab: string): void {
    this.activeTab = tab;
    if (tab === 'kiosk' && this.companyId && this.kioskQuestions.length === 0) {
      this.loadKioskQuestions();
    }
  }

  // ── Kiosk question management ────────────────────────────────────────────────

  loadKioskQuestions(): void {
    if (!this.companyId) return;
    this.kioskQuestionsLoading = true;
    this.kioskService.getManagementQuestions(this.companyId).subscribe({
      next: (questions) => {
        this.kioskQuestions = questions;
        this.kioskQuestionsLoading = false;
      },
      error: () => {
        this.snackBar.open($localize`:@@settings.error_questions:The questions couldn't be loaded. Try again.`, $localize`:@@settings.close:Close`, { duration: 3000 });
        this.kioskQuestionsLoading = false;
      }
    });
  }

  openNewQuestionForm(): void {
    this.editingQuestion = null;
    this.questionForm = this.blankQuestionForm();
    this.questionOptionsText = '';
    this.questionError = '';
    this.showQuestionForm = true;
  }

  openEditQuestionForm(q: KioskQuestion): void {
    this.editingQuestion = q;
    this.questionForm = {
      questionText: q.questionText,
      questionType: q.questionType,
      options: q.options ? [...q.options] : [],
      isRequired: q.isRequired,
      isActive: q.isActive,
      displayOrder: q.displayOrder,
    };
    this.questionOptionsText = q.options ? q.options.join('\n') : '';
    this.questionError = '';
    this.showQuestionForm = true;
  }

  cancelQuestionForm(): void {
    this.showQuestionForm = false;
    this.editingQuestion = null;
  }

  saveQuestion(): void {
    if (!this.companyId || !this.questionForm.questionText.trim()) return;

    this.questionForm.options = this.questionForm.questionType === 'multiple_choice'
      ? [...new Set(this.questionOptionsText.split('\n').map(o => o.trim()).filter(o => o.length > 0))]
      : undefined;
    this.questionError = this.questionForm.options && this.questionForm.options.length < 2 ? this.questionProblem('question_options') : '';
    if (this.questionError) return;

    this.savingQuestion = true;

    if (this.editingQuestion) {
      this.kioskService.updateQuestion(this.companyId, this.editingQuestion.questionId, this.questionForm).subscribe({
        next: (updated) => {
          const idx = this.kioskQuestions.findIndex(q => q.questionId === updated.questionId);
          if (idx !== -1) this.kioskQuestions[idx] = updated;
          this.showQuestionForm = false;
          this.savingQuestion = false;
          this.snackBar.open($localize`:@@settings.question_saved:Question saved`, $localize`:@@settings.close:Close`, { duration: 2000 });
        },
        error: (e) => {
          this.snackBar.open(this.questionProblem(e?.error?.code), $localize`:@@settings.close:Close`, { duration: 3000 });
          this.savingQuestion = false;
        }
      });
    } else {
      this.kioskService.createQuestion(this.companyId, this.questionForm).subscribe({
        next: (created) => {
          this.kioskQuestions.push(created);
          this.showQuestionForm = false;
          this.savingQuestion = false;
          this.snackBar.open($localize`:@@settings.question_saved:Question saved`, $localize`:@@settings.close:Close`, { duration: 2000 });
        },
        error: (e) => {
          this.snackBar.open(this.questionProblem(e?.error?.code), $localize`:@@settings.close:Close`, { duration: 3000 });
          this.savingQuestion = false;
        }
      });
    }
  }

  deleteQuestion(q: KioskQuestion): void {
    if (!this.companyId) return;
    const companyId = this.companyId;
    this.confirms.ask({
      message: $localize`:@@settings.confirm_delete_question:Delete "${q.questionText}:question:"?`,
      confirm: $localize`:@@settings.delete_question_yes:Delete question`,
      danger: true,
    }).subscribe((yes) => {
      if (!yes) return;
      this.kioskService.deleteQuestion(companyId, q.questionId).subscribe({
        next: () => {
          this.kioskQuestions = this.kioskQuestions.filter(x => x.questionId !== q.questionId);
          this.snackBar.open($localize`:@@settings.question_deleted:Question deleted`, $localize`:@@settings.close:Close`, { duration: 2000 });
        },
        error: () => this.snackBar.open($localize`:@@settings.error_question_delete:The question wasn't deleted. Try again.`, $localize`:@@settings.close:Close`, { duration: 3000 })
      });
    });
  }

  questionTypeLabel(type: string): string {
    switch (type) {
      case 'yes_no': return $localize`:@@settings.q_yes_no:Yes / No`;
      case 'multiple_choice': return $localize`:@@settings.q_multiple_choice:Multiple Choice`;
      case 'text': return $localize`:@@settings.q_free_text:Free Text`;
      default: return type;
    }
  }

  editLabel(q: KioskQuestion): string {
    return $localize`:@@settings.edit_question_named:Edit question: ${q.questionText}:question:`;
  }

  deleteLabel(q: KioskQuestion): string {
    return $localize`:@@settings.delete_question_named:Delete question: ${q.questionText}:question:`;
  }

  private questionProblem(code?: string): string {
    switch (code) {
      case 'question_options': return $localize`:@@settings.question_needs_options:Multiple choice needs at least two different options, one per line.`;
      case 'question_type': return $localize`:@@settings.question_needs_type:Choose a question type.`;
      default: return $localize`:@@settings.error_question:The question wasn't saved. Try again.`;
    }
  }

  private blankQuestionForm(): CreateKioskQuestionDto {
    return {
      questionText: '',
      questionType: 'yes_no',
      options: [],
      isRequired: false,
      isActive: true,
      displayOrder: 0,
    };
  }
}
