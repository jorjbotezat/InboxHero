import { Component, inject, computed, ChangeDetectionStrategy } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { NotificationService } from '../../shared/services/notification.service';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatCheckboxModule,
    MatIconModule
  ],
  templateUrl: './settings.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './settings.component.scss'
})
export class SettingsComponent {
  private fb = inject(FormBuilder);
  private notifications = inject(NotificationService);
  private authService = inject(AuthService);
  private router = inject(Router);

  isPlatformAdmin = computed(() => this.authService.hasRole('PlatformAdmin'));

  form: FormGroup = this.fb.group({
    appName: ['InboxHero Platform'],
    emailNotifications: [true]
  });

  onSave(): void {
    this.notifications.success('Settings saved successfully');
  }

  switchTenant(): void {
    this.router.navigate(['/select-tenant']);
  }

  signOut(): void {
    this.authService.logout();
  }
}
