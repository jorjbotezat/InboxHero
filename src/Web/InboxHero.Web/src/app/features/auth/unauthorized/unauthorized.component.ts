import { Component } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-unauthorized',
  standalone: true,
  imports: [MatCardModule, MatButtonModule, MatIconModule, RouterLink],
  template: `
    <div class="unauthorized-container">
      <mat-card class="unauthorized-card">
        <mat-card-content>
          <mat-icon class="error-icon">lock</mat-icon>
          <h1>Access Restricted</h1>
          <p>
            You are authenticated, but you don't have access to any workspaces.
            Please contact your system administrator to be assigned to a tenant.
          </p>
          <div class="actions">
            <button mat-flat-button color="primary" routerLink="/login">
              Back to Login
            </button>
          </div>
        </mat-card-content>
      </mat-card>
    </div>
  `,
  styles: [`
    .unauthorized-container {
      height: 100vh;
      display: flex;
      align-items: center;
      justify-content: center;
      background: #f5f5f5;
      padding: 24px;
    }
    .unauthorized-card {
      max-width: 480px;
      text-align: center;
      padding: 32px;
      border-radius: 12px;
    }
    .error-icon {
      font-size: 64px;
      width: 64px;
      height: 64px;
      color: #dc2626;
      margin-bottom: 16px;
    }
    h1 { margin-bottom: 16px; }
    p { color: rgba(0,0,0,0.6); margin-bottom: 24px; line-height: 1.5; }
  `]
})
export class UnauthorizedComponent {}
