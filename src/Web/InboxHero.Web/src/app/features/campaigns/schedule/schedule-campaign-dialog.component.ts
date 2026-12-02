import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatIconModule } from '@angular/material/icon';
import { provideNativeDateAdapter } from '@angular/material/core';

export interface ScheduleCampaignDialogData {
  campaignName: string;
}

@Component({
  selector: 'app-schedule-campaign-dialog',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatDatepickerModule,
    MatIconModule
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './schedule-campaign-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './schedule-campaign-dialog.component.scss'
})
export class ScheduleCampaignDialogComponent {
  private fb = inject(FormBuilder);
  dialogRef = inject(MatDialogRef<ScheduleCampaignDialogComponent>);
  data = inject<ScheduleCampaignDialogData>(MAT_DIALOG_DATA);

  readonly minDate = this.getStartOfToday();
  readonly userTimeZone = Intl.DateTimeFormat().resolvedOptions().timeZone || 'Local';
  readonly timeZoneOffset = this.getTimeZoneOffsetString();

  form: FormGroup = this.createForm();

  private getStartOfToday(): Date {
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    return today;
  }

  private getTimeZoneOffsetString(): string {
    const offsetMin = -new Date().getTimezoneOffset();
    const sign = offsetMin >= 0 ? '+' : '-';
    const hours = Math.floor(Math.abs(offsetMin) / 60);
    const mins = Math.abs(offsetMin) % 60;
    return `UTC${sign}${hours}${mins > 0 ? `:${String(mins).padStart(2, '0')}` : ''}`;
  }

  private createForm(): FormGroup {
    // Default to 30 minutes from now, rounded up to the nearest 5-minute interval
    const defaultDate = new Date(Date.now() + 30 * 60_000);
    const remainder = defaultDate.getMinutes() % 5;
    if (remainder !== 0) {
      defaultDate.setMinutes(defaultDate.getMinutes() + (5 - remainder));
    }

    const timeStr = `${String(defaultDate.getHours()).padStart(2, '0')}:${String(defaultDate.getMinutes()).padStart(2, '0')}`;

    return this.fb.group({
      date: [defaultDate, Validators.required],
      time: [timeStr, [Validators.required, Validators.pattern(/^([0-1]?[0-9]|2[0-3]):[0-5][0-9]$/)]]
    });
  }

  applyPreset(preset: '30m' | '1h' | '3h' | 'tomorrow-morning' | 'tomorrow-afternoon'): void {
    const now = new Date();
    let target: Date;

    switch (preset) {
      case '30m':
        target = new Date(now.getTime() + 30 * 60_000);
        break;
      case '1h':
        target = new Date(now.getTime() + 60 * 60_000);
        break;
      case '3h':
        target = new Date(now.getTime() + 180 * 60_000);
        break;
      case 'tomorrow-morning':
        target = new Date(now);
        target.setDate(target.getDate() + 1);
        target.setHours(9, 0, 0, 0);
        break;
      case 'tomorrow-afternoon':
        target = new Date(now);
        target.setDate(target.getDate() + 1);
        target.setHours(14, 0, 0, 0);
        break;
    }

    const timeStr = `${String(target.getHours()).padStart(2, '0')}:${String(target.getMinutes()).padStart(2, '0')}`;

    this.form.patchValue({
      date: target,
      time: timeStr
    });
    this.form.markAsDirty();
  }

  getCombinedLocalDateTime(): Date | null {
    const dateVal = this.form.get('date')?.value;
    const timeVal = this.form.get('time')?.value;

    if (!dateVal || !timeVal) {
      return null;
    }

    const date = dateVal instanceof Date ? dateVal : new Date(dateVal);
    if (Number.isNaN(date.getTime())) {
      return null;
    }

    const [hoursStr, minutesStr] = String(timeVal).split(':');
    const hours = Number.parseInt(hoursStr, 10);
    const minutes = Number.parseInt(minutesStr, 10);

    if (Number.isNaN(hours) || Number.isNaN(minutes)) {
      return null;
    }

    const result = new Date(date);
    result.setHours(hours, minutes, 0, 0);
    return result;
  }

  get isFutureTime(): boolean {
    const combined = this.getCombinedLocalDateTime();
    if (!combined) {
      return false;
    }
    return combined.getTime() > Date.now();
  }

  get localFormattedTime(): string | null {
    const combined = this.getCombinedLocalDateTime();
    if (!combined) {
      return null;
    }

    return combined.toLocaleString(undefined, {
      weekday: 'short',
      month: 'short',
      day: 'numeric',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit'
    });
  }

  get utcFormattedTime(): string | null {
    const combined = this.getCombinedLocalDateTime();
    if (!combined) {
      return null;
    }
    return combined.toISOString();
  }

  get relativeTimeString(): string {
    const combined = this.getCombinedLocalDateTime();
    if (!combined) {
      return '';
    }

    const diffMs = combined.getTime() - Date.now();
    if (diffMs <= 0) {
      return 'in the past';
    }

    const diffMins = Math.round(diffMs / 60_000);
    if (diffMins < 60) {
      return `in ${diffMins} min${diffMins === 1 ? '' : 's'}`;
    }

    const diffHours = Math.floor(diffMins / 60);
    const remMins = diffMins % 60;
    if (diffHours < 24) {
      return remMins > 0
        ? `in ${diffHours} hr${diffHours === 1 ? '' : 's'} ${remMins} min`
        : `in ${diffHours} hour${diffHours === 1 ? '' : 's'}`;
    }

    const diffDays = Math.floor(diffHours / 24);
    const remHours = diffHours % 24;
    return remHours > 0
      ? `in ${diffDays} day${diffDays === 1 ? '' : 's'} ${remHours} hr${remHours === 1 ? '' : 's'}`
      : `in ${diffDays} day${diffDays === 1 ? '' : 's'}`;
  }

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const localDate = this.getCombinedLocalDateTime();
    if (!localDate || !this.isFutureTime) {
      this.form.markAllAsTouched();
      return;
    }

    // Convert local user time to ISO 8601 UTC timestamp (e.g., 2026-10-24T08:00:00.000Z)
    const utcIsoString = localDate.toISOString();
    this.dialogRef.close(utcIsoString);
  }
}
