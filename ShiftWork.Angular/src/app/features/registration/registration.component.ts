import { LzLogoComponent } from 'src/app/shared/ui';
import '@angular/localize/init';
import { Component, Inject, LOCALE_ID, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { RegistrationService } from '../../core/services/registration.service';
import { accountProblem, problemCode } from '../../core/utils/account-problem';

@Component({
  standalone: true,
  imports: [LzLogoComponent, CommonModule, ReactiveFormsModule, RouterModule],
  selector: 'app-registration',
  templateUrl: './registration.component.html',
  styleUrls: ['./registration.component.css']
})
export class RegistrationComponent implements OnInit {
  currentStep = 1;
  totalSteps = 3;
  isLoading = false;
  errorMessage = '';

  userForm!: FormGroup;
  companyForm!: FormGroup;

  /** Time zones already offered in the template's select. */
  private readonly listedTimeZones = ['UTC', 'America/New_York', 'America/Chicago', 'America/Denver',
    'America/Los_Angeles', 'Europe/London', 'Europe/Paris', 'Asia/Tokyo'];
  detectedTimeZone = 'UTC';

  constructor(
    private fb: FormBuilder,
    private registrationService: RegistrationService,
    private router: Router,
    @Inject(LOCALE_ID) private locale: string
  ) {}

  ngOnInit(): void {
    this.detectedTimeZone = this.detectTimeZone();

    this.userForm = this.fb.group({
      displayName: ['', [Validators.required, Validators.minLength(2)]],
      email: ['', [Validators.required, Validators.email]]
    });

    this.companyForm = this.fb.group({
      companyName: ['', [Validators.required, Validators.minLength(2)]],
      companyEmail: ['', [Validators.required, Validators.email]],
      companyPhone: [''],
      timeZone: [this.detectedTimeZone, Validators.required]
    });
  }

  get isStep1Valid(): boolean { return this.userForm.valid; }
  get isStep2Valid(): boolean { return this.companyForm.valid; }

  /** True when the browser's zone isn't one of the fixed options, so the select must offer it too. */
  get showDetectedTimeZone(): boolean {
    return !this.listedTimeZones.includes(this.detectedTimeZone);
  }

  nextStep(): void {
    if (this.currentStep === 1) {
      // Most small companies use the owner's email; don't make them type it twice.
      const companyEmail = this.companyForm.get('companyEmail');
      if (companyEmail && !companyEmail.value && !companyEmail.dirty) {
        companyEmail.setValue(this.userForm.value.email);
      }
    }
    if (this.currentStep < this.totalSteps) this.currentStep++;
  }

  prevStep(): void {
    if (this.currentStep > 1) this.currentStep--;
  }

  async onSubmit(): Promise<void> {
    if (!this.userForm.valid || !this.companyForm.valid) return;

    this.isLoading = true;
    this.errorMessage = '';
    try {
      const { email, displayName } = this.userForm.value;
      const { companyName, companyEmail, companyPhone, timeZone } = this.companyForm.value;
      await firstValueFrom(this.registrationService.signUp({
        email, displayName, companyName, companyEmail, companyPhone: companyPhone || undefined, timeZone, language: this.locale.slice(0, 2)
      }));
      await this.router.navigate(['/register/verify'], { state: { email } });
    } catch (err) {
      this.errorMessage = accountProblem(problemCode(err));
    } finally {
      this.isLoading = false;
    }
  }

  private detectTimeZone(): string {
    try {
      return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
    } catch {
      return 'UTC';
    }
  }
}
