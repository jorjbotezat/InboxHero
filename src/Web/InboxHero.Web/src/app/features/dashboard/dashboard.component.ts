import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatDividerModule } from '@angular/material/divider';
import { StatCardComponent } from '../../shared/components/stat-card/stat-card.component';
import { DashboardService, DashboardStats } from './dashboard.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [
    CommonModule,
    RouterModule,
    MatCardModule,
    MatIconModule,
    MatListModule,
    MatDividerModule,
    StatCardComponent
  ],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss'
})
export class DashboardComponent implements OnInit {
  private dashboardService = inject(DashboardService);
  
  stats: DashboardStats = {
    totalContacts: 0,
    contactGrowthPercentage: 0,
    contactsLastUpdated: '',
    activeCampaigns: 0,
    totalSegments: 0,
    totalTemplates: 0
  };

  recentActivities = [
    {
      icon: 'campaign',
      iconColor: 'primary',
      message: 'Campaign "Q3 Product Update" sent',
      time: '2 hours ago'
    },
    {
      icon: 'filter_list',
      iconColor: 'accent',
      message: 'New segment "Loyalty Members" created',
      time: '1 day ago'
    },
    {
      icon: 'edit',
      iconColor: 'warn',
      message: 'Email Template "Welcome Series" modified',
      time: '3 days ago'
    }
  ];

  ngOnInit(): void {
    this.loadStats();
  }

  get contactGrowthBadge(): string {
    const growth = this.stats.contactGrowthPercentage;
    if (growth > 0) {
      return `+${growth}%`;
    } else if (growth < 0) {
      return `${growth}%`;
    }
    return '0%';
  }

  get contactGrowthColor(): 'primary' | 'accent' | 'warn' {
    const growth = this.stats.contactGrowthPercentage;
    if (growth > 0) return 'primary';
    if (growth < 0) return 'warn';
    return 'accent';
  }

  get contactsLastUpdatedText(): string {
    if (!this.stats.contactsLastUpdated) return 'Not available';
    
    const lastUpdated = new Date(this.stats.contactsLastUpdated);
    const now = new Date();
    const diffMs = now.getTime() - lastUpdated.getTime();
    const diffMinutes = Math.floor(diffMs / 60000);
    
    if (diffMinutes < 1) return 'Updated just now';
    if (diffMinutes < 60) return `Updated ${diffMinutes} min ago`;
    
    const diffHours = Math.floor(diffMinutes / 60);
    if (diffHours < 24) return `Updated ${diffHours}h ago`;
    
    const diffDays = Math.floor(diffHours / 24);
    return `Updated ${diffDays}d ago`;
  }

  private loadStats(): void {
    this.dashboardService.getStats().subscribe({
      next: (stats) => {
        this.stats = stats;
      },
      error: (error) => {
        console.error('Failed to load dashboard stats:', error);
      }
    });
  }
}
