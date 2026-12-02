import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { DatePipe } from '@angular/common';
import { AcceptInvitationService } from './accept-invitation.service';
import { InvitationPreviewResponse } from './models/invitation.model';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';

@Component({
  selector: 'app-accept-invitation',
  standalone: true,
  imports: [
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatChipsModule,
    MatProgressSpinnerModule,
    DatePipe
  ],
  templateUrl: './accept-invitation.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './accept-invitation.component.scss'
})
export class AcceptInvitationComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private invitationService = inject(AcceptInvitationService);
  private authService = inject(AuthService);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  token = signal<string | null>(null);
  completionToken = signal<string | null>(null);
  isCompleteFlow = signal(false);

  preview = signal<InvitationPreviewResponse | null>(null);
  isLoading = signal(true);
  isProcessing = signal(false);
  passwordSetupSent = signal(false);
  passwordSetupMessage = signal('');
  acceptedSuccess = signal(false);
  errorMessage = signal<string | null>(null);
  isAuthenticated = signal(false);

  ngOnInit(): void {
    const rawToken = this.route.snapshot.queryParamMap.get('token');
    const rawCompletionToken = this.route.snapshot.queryParamMap.get('completionToken');
    const isComplete = this.route.snapshot.queryParamMap.get('complete') === 'true';

    this.token.set(rawToken);
    this.completionToken.set(rawCompletionToken);
    this.isCompleteFlow.set(isComplete);

    this.authService.isAuthenticated$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(isAuth => {
        this.isAuthenticated.set(isAuth);
      });

    if (rawCompletionToken && isComplete) {
      // Completed password setup flow in Keycloak, now finalize acceptance
      this.acceptWithTokens(null, rawCompletionToken);
    } else if (rawToken) {
      this.loadPreview(rawToken);
    } else {
      this.isLoading.set(false);
      this.errorMessage.set('No invitation token provided. Please check the invitation link you received.');
    }
  }

  loadPreview(token: string): void {
    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.invitationService.getPreview(token)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (preview: InvitationPreviewResponse) => {
          this.preview.set(preview);
          this.isLoading.set(false);
        },
        error: (err) => {
          this.isLoading.set(false);
          const detail = err?.error?.detail || err?.error?.title || 'This invitation is invalid, has expired, or has already been accepted.';
          this.errorMessage.set(detail);
        }
      });
  }

  startPasswordSetup(): void {
    const rawToken = this.token();
    if (!rawToken) return;

    this.isProcessing.set(true);
    this.invitationService.startHostedPasswordSetup(rawToken)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.passwordSetupSent.set(true);
          this.passwordSetupMessage.set(res.message || 'Password setup instructions have been sent to your email.');
          this.notifications.success('Password setup instructions sent');
          this.isProcessing.set(false);
        },
        error: (err) => {
          this.isProcessing.set(false);
          const detail = err?.error?.detail || 'Failed to start password setup. Please try again.';
          this.notifications.error(detail);
        }
      });
  }

  login(): void {
    const token = this.token();
    if (!token) {
      return;
    }

    const returnUrl = this.router.createUrlTree(
      ['/auth/accept-invitation'],
      { queryParams: { token } }
    ).toString();
    this.authService.login(returnUrl);
  }

  accept(): void {
    this.acceptWithTokens(this.token(), this.completionToken());
  }

  private acceptWithTokens(token: string | null, completionToken: string | null): void {
    this.isLoading.set(true);
    this.isProcessing.set(true);
    this.errorMessage.set(null);

    this.invitationService.acceptInvitation({ token, completionToken })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.acceptedSuccess.set(true);
          this.notifications.success('Invitation accepted successfully! Joining workspace...');
          this.authService.setCurrentTenantId(response.tenantId);

          this.authService.forceRefresh().subscribe({
            next: () => {
              this.router.navigate(['/dashboard']);
            },
            error: () => {
              this.router.navigate(['/dashboard']);
            }
          });
        },
        error: (err) => {
          this.isLoading.set(false);
          this.isProcessing.set(false);
          const detail = err?.error?.detail || err?.error?.title || 'Failed to accept invitation. The invitation may have expired or already been accepted.';
          this.errorMessage.set(detail);
        }
      });
  }
}
