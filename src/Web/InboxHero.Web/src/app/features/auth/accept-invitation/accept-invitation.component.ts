import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { take } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { AcceptInvitationService, InvitationPreview } from './accept-invitation.service';

@Component({
  selector: 'app-accept-invitation',
  standalone: true,
  imports: [
    CommonModule,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './accept-invitation.component.html',
  styleUrl: './accept-invitation.component.scss'
})
export class AcceptInvitationComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly authService = inject(AuthService);
  private readonly invitationService = inject(AcceptInvitationService);
  private readonly notifications = inject(NotificationService);

  readonly isLoading = signal(true);
  readonly isSubmitting = signal(false);
  readonly preview = signal<InvitationPreview | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly successMessage = signal<string | null>(null);
  readonly setupEmailSent = signal(false);

  private token: string | null = null;
  private completionToken: string | null = null;

  ngOnInit(): void {
      this.route.queryParamMap.pipe(take(1)).subscribe(params => {
      const token = params.get('token')?.trim();
      const completionToken = params.get('completionToken')?.trim();

      if (!token && !completionToken) {
        this.loadError.set('Invitation token is missing from the link.');
        this.isLoading.set(false);
        return;
      }

      this.token = token ?? null;
      this.completionToken = completionToken ?? null;
      const completeAfterReturn = params.get('complete') === 'true';
      this.loadPreview(this.token, this.completionToken, completeAfterReturn);
    });
  }

  startPasswordSetup(): void {
    const preview = this.preview();
    if (!preview || !this.token || !preview.requiresPasswordSetup) {
      return;
    }

    this.isSubmitting.set(true);

    this.invitationService.startHostedPasswordSetup(this.token).subscribe({
      next: () => {
        this.setupEmailSent.set(true);
        this.notifications.success('Password setup email sent');
        this.isSubmitting.set(false);
      },
      error: (error: unknown) => {
        this.notifications.error(this.getErrorMessage(error, 'Failed to start the Keycloak password setup flow.'));
        this.isSubmitting.set(false);
      }
    });
  }

  signInWithKeycloak(): void {
    const preview = this.preview();
    if (!preview || !this.token || preview.requiresPasswordSetup) {
      return;
    }

    this.authService.loginForInvitation(this.token, preview.inviteeEmail);
  }

  navigateToLogin(): void {
    void this.router.navigate(['/login']);
  }

  canStartPasswordSetup(): boolean {
    const preview = this.preview();
    return !!preview && preview.requiresPasswordSetup && !this.isLoading() && !this.isSubmitting();
  }

  canSignInWithKeycloak(): boolean {
    const preview = this.preview();
    return !!preview && !preview.requiresPasswordSetup && !this.isLoading() && !this.isSubmitting();
  }

  private loadPreview(token: string | null, completionToken: string | null, completeAfterReturn: boolean): void {
    this.isLoading.set(true);
    this.invitationService.getPreview(token ?? undefined, completionToken ?? undefined).subscribe({
      next: preview => {
        this.preview.set(preview);
        this.isLoading.set(false);
        this.tryCompleteAfterHostedFlow(preview, completeAfterReturn);
      },
      error: (error: unknown) => {
        this.loadError.set(this.getErrorMessage(error, 'We could not load this invitation.'));
        this.isLoading.set(false);
      }
    });
  }

  private tryCompleteAfterHostedFlow(preview: InvitationPreview, completeAfterReturn: boolean): void {
    if ((this.token === null && this.completionToken === null) || this.isSubmitting()) {
      return;
    }

    if (completeAfterReturn) {
      if (preview.requiresPasswordSetup) {
        this.loadError.set('Password setup is not complete yet. Finish the Keycloak flow and try the invitation link again.');
        return;
      }

      this.completeInvitation(preview);
      return;
    }

    if (!preview.requiresPasswordSetup && this.authService.isAuthenticatedSync()) {
      const currentUserEmail = this.authService.currentUserEmail();
      if (currentUserEmail &&
          currentUserEmail.toLowerCase() !== preview.inviteeEmail.toLowerCase()) {
        this.loadError.set('You signed in with a different account than the one that was invited.');
        return;
      }

      this.completeInvitation(preview);
    }
  }

  private completeInvitation(preview: InvitationPreview): void {
    this.isSubmitting.set(true);
    const tokenToAccept = this.token;
    const completionTokenToAccept = this.completionToken;
    this.token = null;
    this.completionToken = null;

    this.invitationService.acceptInvitation(tokenToAccept ?? undefined, completionTokenToAccept ?? undefined).subscribe({
      next: () => {
        if (this.authService.isAuthenticatedSync()) {
          this.authService.forceRefreshSession().subscribe({
            next: () => {
              this.authService.setCurrentTenantId(preview.tenantId);
              this.notifications.success('Invitation accepted');
              this.isSubmitting.set(false);
              void this.router.navigate(['/dashboard']);
            },
            error: () => {
              this.successMessage.set('Invitation accepted. Sign in again to load your workspace.');
              this.isSubmitting.set(false);
            }
          });
          return;
        }

        this.successMessage.set('Invitation accepted. Sign in to access your workspace.');
        this.notifications.success('Invitation accepted');
        this.isSubmitting.set(false);
      },
      error: (error: unknown) => {
        this.notifications.error(this.getErrorMessage(error, 'Failed to accept invitation.'));
        this.isSubmitting.set(false);
      }
    });
  }

  private getErrorMessage(error: unknown, fallback: string): string {
    const detail = (error as { error?: { detail?: unknown; title?: unknown } })?.error?.detail
      ?? (error as { error?: { detail?: unknown; title?: unknown } })?.error?.title;

    return typeof detail === 'string' && detail.length > 0
      ? detail
      : fallback;
  }
}
