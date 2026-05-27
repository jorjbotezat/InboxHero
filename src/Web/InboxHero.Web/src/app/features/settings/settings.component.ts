import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { IdentityService } from '../../core/auth/identity.service';
import { AuthorizationService } from '../../core/auth/authorization.service';
import { TenantStateService } from '../../core/auth/tenant-state.service';
import { NotificationService } from '../../shared/services/notification.service';
import { ContactSchemaComponent } from './contact-schema/contact-schema.component';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatFormFieldModule,
    MatInputModule,
    MatCheckboxModule,
    ContactSchemaComponent
  ],
  templateUrl: './settings.component.html',
  styleUrl: './settings.component.scss'
})
export class SettingsComponent {
  private readonly identity = inject(IdentityService);
  private readonly authz = inject(AuthorizationService);
  private readonly tenantState = inject(TenantStateService);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly notifications = inject(NotificationService);

  userContext = this.identity.userContext;
  isPlatformAdmin = this.authz.isPlatformAdmin;

  form = this.fb.group({
    appName: ['InboxHero'],
    emailNotifications: [true]
  });

  onSave(): void {
    this.notifications.success('Settings saved successfully');
  }

  signOut(): void {
    this.identity.logout().subscribe();
  }

  switchTenant(): void {
    this.tenantState.clearTenant();
    this.router.navigate(['/select-tenant']);
  }
}
