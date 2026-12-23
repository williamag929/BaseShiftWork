import { Component, Inject } from '@angular/core';
import { MatDialogRef, MatDialogModule, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { FormsModule } from '@angular/forms';
import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { environment } from 'src/environments/environment';
import { catchError } from 'rxjs/operators';
import { of } from 'rxjs';

@Component({
  selector: 'app-admin-password-dialog',
  templateUrl: './admin-password-dialog.component.html',
  styleUrls: ['./admin-password-dialog.component.css'],
  standalone: true,
  imports: [MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatProgressSpinnerModule, FormsModule, CommonModule]
})
export class AdminPasswordDialogComponent {
  password = '';
  errorMessage = '';
  isVerifying = false;
  private readonly apiUrl = environment.apiUrl;

  constructor(
    public dialogRef: MatDialogRef<AdminPasswordDialogComponent>,
    private http: HttpClient,
    @Inject(MAT_DIALOG_DATA) public data: { companyId: string }
  ) { }

  onNoClick(): void {
    this.dialogRef.close(false);
  }

  onVerify(): void {
    if (!this.password) {
      this.errorMessage = $localize`:@@kiosk_admin_pwd.required:Enter the password.`;
      return;
    }

    this.isVerifying = true;
    this.errorMessage = '';

    const companyId = this.data?.companyId || '';
    this.http.post<{ verified: boolean; reason?: string | null }>(`${this.apiUrl}/kiosk/${companyId}/verify-admin-password`, { password: this.password })
      .pipe(
        catchError(err => {
          console.error('Admin password verification error:', err);
          return of({ verified: false, reason: err.status === 429 ? 'too_many' : 'failed' });
        })
      )
      .subscribe(response => {
        this.isVerifying = false;
        
        if (response.verified) {
          this.dialogRef.close(true);
        } else {
          this.errorMessage = this.refusal(response.reason);
          this.password = '';
        }
      });
  }

  private refusal(reason?: string | null): string {
    switch (reason) {
      case 'not_set':
        return $localize`:@@kiosk_admin_pwd.not_set:No password is set yet. Set one in Company Settings, Kiosk tab.`;
      case 'too_many':
        return $localize`:@@kiosk_admin_pwd.too_many:Too many wrong passwords. Wait 15 minutes and try again.`;
      case 'failed':
        return $localize`:@@kiosk_admin_pwd.failed:The password could not be checked. Try again.`;
      default:
        return $localize`:@@kiosk_admin_pwd.wrong:Incorrect password.`;
    }
  }
}
