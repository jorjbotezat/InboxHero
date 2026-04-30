import { Component, OnInit, signal, inject, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatIconModule } from '@angular/material/icon';
import { AcceptInvitationService, InvitationPreview } from './accept-invitation.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { IdentityService } from '../../../core/auth/identity.service';
import { TenantStateService } from '../../../core/auth/tenant-state.service';

@Component({
  selector: 'app-accept-invitation',
  standalone: true,
  imports: [
    CommonModule,
    MatCardModule,
    MatButtonModule,
    MatProgressSpinnerModule,
    MatIconModule
  ],
  templateUrl: './accept-invitation.component.html',
  styleUrl: './accept-invitation.component.scss'
})
export class AcceptInvitationComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly invitationService = inject(AcceptInvitationService);
  private readonly identity = inject(IdentityService);
  private readonly tenantState = inject(TenantStateService);
  private readonly notifications = inject(NotificationService);

  token = '';
  isLoading = signal(true);
  preview = signal<InvitationPreview | null>(null);
  loadError = signal<string | null>(null);
  isSubmitting = signal(false);
  successMessage = signal<string | null>(null);
  setupEmailSent = signal(false);

  canStartPasswordSetup = computed(() => !this.isSubmitting() && !this.setupEmailSent());
  canSignInWithKeycloak = computed(() => !this.isSubmitting());

  ngOnInit(): void {
    this.token = this.route.snapshot.queryParamMap.get('token') || '';
    const complete = this.route.snapshot.queryParamMap.get('complete') === 'true';

    if (!this.token) {
      this.loadError.set('Invalid invitation link');
      this.isLoading.set(false);
      return;
    }

    if (complete) {
      this.finishAcceptance();
    } else {
      this.loadPreview();
    }
  }

  loadPreview(): void {
    this.invitationService.getPreview(this.token).subscribe({
      next: (invitation) => {
        this.preview.set(invitation);
        this.isLoading.set(false);
      },
      error: () => {
        this.loadError.set('This invitation is invalid or has expired');
        this.isLoading.set(false);
      }
    });
  }

  startPasswordSetup(): void {
    this.isSubmitting.set(true);
    this.invitationService.startHostedPasswordSetup(this.token).subscribe({
      next: () => {
        this.setupEmailSent.set(true);
        this.isSubmitting.set(false);
        this.notifications.success('Password setup email sent');
      },
      error: () => {
        this.isSubmitting.set(false);
      }
    });
  }

  signInWithKeycloak(): void {
    const invitation = this.preview();
    if (!invitation) return;
    this.identity.loginForInvitation(this.token, invitation.inviteeEmail);
  }

  navigateToLogin(): void {
    this.router.navigate(['/login']);
  }

  private finishAcceptance(): void {
    this.isSubmitting.set(true);
    this.isLoading.set(false);

    this.invitationService.getPreview(this.token).subscribe({
      next: (invitation) => {
        this.preview.set(invitation);
        
        if (this.identity.isAuthenticated()) {
          this.identity.forceRefresh().subscribe({
            next: () => {
              this.invitationService.acceptInvitation(this.token).subscribe({
                next: () => {
                  this.successMessage.set(`Welcome to ${invitation.tenantName}!`);
                  this.notifications.success(`Welcome to ${invitation.tenantName}!`);
                  this.tenantState.setTenantId(invitation.tenantId);
                  setTimeout(() => this.router.navigate(['/dashboard']), 2000);
                },
                error: (err) => {
                  this.loadError.set(err.error?.detail || 'Failed to accept invitation');
                  this.isSubmitting.set(false);
                }
              });
            },
            error: () => {
              this.loadError.set('Authentication refresh failed');
              this.isSubmitting.set(false);
            }
          });
        }
      },
      error: () => {
        this.loadError.set('Failed to verify invitation after login');
        this.isSubmitting.set(false);
      }
    });
  }
}
