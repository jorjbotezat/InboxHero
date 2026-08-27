import { Component, OnInit, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { take } from 'rxjs';
import { InvitationService } from '../invitation.service';
import { NotificationService } from '../../../shared/services/notification.service';

@Component({
  selector: 'app-accept-invitation',
  standalone: true,
  imports: [MatButtonModule, MatCardModule, MatIconModule, MatProgressSpinnerModule],
  templateUrl: './accept-invitation.component.html',
  styleUrl: './accept-invitation.component.scss'
})
export class AcceptInvitationComponent implements OnInit {
  private static readonly fallbackAcceptanceError =
    'We could not accept this invitation. Please try again or contact your workspace owner for help.';

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly invitationService = inject(InvitationService);
  private readonly notifications = inject(NotificationService);

  token = signal<string | null>(null);
  isAccepting = signal(false);
  isAccepted = signal(false);
  hasAcceptanceError = signal(false);
  acceptanceErrorMessage = signal<string | null>(null);

  ngOnInit(): void {
    this.route.queryParamMap.pipe(take(1)).subscribe(params => {
      this.token.set(params.get('token'));
    });
  }

  accept(): void {
    const token = this.token();
    if (!token || this.isAccepting() || this.isAccepted()) {
      return;
    }

    this.isAccepting.set(true);
    this.hasAcceptanceError.set(false);
    this.acceptanceErrorMessage.set(null);
    this.invitationService.acceptInvitation(token).subscribe({
      next: () => {
        this.isAccepting.set(false);
        this.isAccepted.set(true);
        this.notifications.success('Invitation accepted. You can now sign in.');
      },
      error: (error: unknown) => {
        this.isAccepting.set(false);
        this.hasAcceptanceError.set(true);
        this.acceptanceErrorMessage.set(this.getAcceptanceErrorMessage(error));
      }
    });
  }

  signIn(): void {
    this.router.navigate(['/login']);
  }

  private getAcceptanceErrorMessage(error: unknown): string {
    const detail = error instanceof HttpErrorResponse ? error.error?.detail : undefined;

    return typeof detail === 'string' && detail.trim()
      ? detail.trim()
      : AcceptInvitationComponent.fallbackAcceptanceError;
  }
}
