import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import {
  ScheduleCampaignDialogComponent,
  ScheduleCampaignDialogData
} from './schedule-campaign-dialog.component';

describe('ScheduleCampaignDialogComponent', () => {
  let component: ScheduleCampaignDialogComponent;
  let fixture: ComponentFixture<ScheduleCampaignDialogComponent>;
  let mockDialogRef: jasmine.SpyObj<MatDialogRef<ScheduleCampaignDialogComponent>>;

  const mockDialogData: ScheduleCampaignDialogData = {
    campaignName: 'Black Friday Sale 2026'
  };

  beforeEach(async () => {
    mockDialogRef = jasmine.createSpyObj('MatDialogRef', ['close']);

    await TestBed.configureTestingModule({
      imports: [ScheduleCampaignDialogComponent],
      providers: [
        provideNoopAnimations(),
        { provide: MatDialogRef, useValue: mockDialogRef },
        { provide: MAT_DIALOG_DATA, useValue: mockDialogData }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ScheduleCampaignDialogComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create the dialog component', () => {
    expect(component).toBeTruthy();
    expect(component.data.campaignName).toBe('Black Friday Sale 2026');
  });

  it('should initialize with a future date and time by default', () => {
    expect(component.form.get('date')?.value).toBeTruthy();
    expect(component.form.get('time')?.value).toMatch(/^([0-1]?[0-9]|2[0-3]):[0-5][0-9]$/);
    expect(component.isFutureTime).toBeTrue();
  });

  it('should display the user local timezone', () => {
    expect(component.userTimeZone).toBeTruthy();
    expect(component.timeZoneOffset).toMatch(/^UTC[+-]\d+/);
  });

  it('should update date and time when applying presets', () => {
    component.applyPreset('1h');
    const combined1h = component.getCombinedLocalDateTime();
    expect(combined1h).toBeTruthy();
    expect(combined1h!.getTime()).toBeGreaterThan(Date.now());

    component.applyPreset('tomorrow-morning');
    const combinedTomorrow = component.getCombinedLocalDateTime();
    expect(combinedTomorrow).toBeTruthy();
    expect(combinedTomorrow!.getHours()).toBe(9);
    expect(combinedTomorrow!.getMinutes()).toBe(0);
  });

  it('should detect when scheduled time is in the past', () => {
    const yesterday = new Date();
    yesterday.setDate(yesterday.getDate() - 1);

    component.form.patchValue({
      date: yesterday,
      time: '08:00'
    });

    expect(component.isFutureTime).toBeFalse();
  });

  it('should convert local date and time to ISO UTC string on submit', () => {
    const tomorrow = new Date();
    tomorrow.setDate(tomorrow.getDate() + 1);
    tomorrow.setHours(15, 30, 0, 0);

    component.form.patchValue({
      date: tomorrow,
      time: '15:30'
    });

    component.onSubmit();

    expect(mockDialogRef.close).toHaveBeenCalledTimes(1);
    const submittedVal: string = mockDialogRef.close.calls.mostRecent().args[0];
    expect(submittedVal).toBeTruthy();
    expect(submittedVal.endsWith('Z')).toBeTrue();

    // Verify it parses back to the exact UTC instant of tomorrow 15:30 local
    const parsed = new Date(submittedVal);
    expect(parsed.getTime()).toBe(tomorrow.getTime());
  });

  it('should not submit if scheduled time is in the past', () => {
    const yesterday = new Date();
    yesterday.setDate(yesterday.getDate() - 1);

    component.form.patchValue({
      date: yesterday,
      time: '10:00'
    });

    component.onSubmit();
    expect(mockDialogRef.close).not.toHaveBeenCalled();
  });

  it('should close dialog without value on cancel', () => {
    component.onCancel();
    expect(mockDialogRef.close).toHaveBeenCalledWith();
  });
});
