import { Component, computed, inject, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { MatListModule } from '@angular/material/list';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { AuthService } from '../../../core/auth/auth.service';

interface NavItem {
  path: string;
  label: string;
  icon: string;
}

@Component({
  selector: 'app-sidebar',
  standalone: true,
  imports: [
    RouterLink,
    RouterLinkActive,
    MatListModule,
    MatIconModule,
    MatButtonModule,
    MatDividerModule
  ],
  templateUrl: './sidebar.component.html',
  styleUrl: './sidebar.component.scss'
})
export class SidebarComponent {
  private readonly authService = inject(AuthService);

  isOpen = input(true);
  toggle = output<void>();

  private readonly allNavItems: NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/contacts', label: 'Contacts', icon: 'people' },
    { path: '/segments', label: 'Segments', icon: 'filter_list' },
    { path: '/templates', label: 'Email Templates', icon: 'description' },
    { path: '/campaigns', label: 'Campaigns', icon: 'campaign' },
    { path: '/team', label: 'Team', icon: 'group' }
  ];

  visibleItems = computed(() => this.getRoleBasedMenuItems());

  settingsItem: NavItem = { path: '/settings', label: 'Settings', icon: 'settings' };

  onToggle(): void {
    this.toggle.emit();
  }

  private getRoleBasedMenuItems(): NavItem[] {
    const isTenantOwner = this.authService.hasRole('TenantOwner');
    const isPlatformAdmin = this.authService.hasRole('PlatformAdmin');
    const isContactManager = this.authService.hasRole('ContactManager');
    const isTemplateDesigner = this.authService.hasRole('TemplateDesigner');
    const isCampaignManager = this.authService.hasRole('CampaignManager');
    const isAnalyst = this.authService.hasRole('Analyst');

    // TenantOwner and PlatformAdmin see all items
    if (isTenantOwner || isPlatformAdmin) {
      return this.allNavItems;
    }

    const visibleItems: NavItem[] = [];

    for (const item of this.allNavItems) {
      switch (item.path) {
        case '/dashboard':
          if (isAnalyst) {
            visibleItems.push(item);
          }
          break;
        case '/contacts':
          if (isContactManager || isCampaignManager) {
            visibleItems.push(item);
          }
          break;
        case '/segments':
          if (isCampaignManager) {
            visibleItems.push(item);
          }
          break;
        case '/templates':
          if (isTemplateDesigner || isCampaignManager) {
            visibleItems.push(item);
          }
          break;
        case '/campaigns':
          if (isCampaignManager || isAnalyst) {
            visibleItems.push(item);
          }
          break;
        case '/team':
          // Team visible to all authenticated users
          visibleItems.push(item);
          break;
      }
    }

    // If no matching role, show at least Dashboard
    if (visibleItems.length === 1 && visibleItems[0].path === '/team') {
      const dashboardItem = this.allNavItems.find(item => item.path === '/dashboard');
      if (dashboardItem) {
        visibleItems.unshift(dashboardItem);
      }
    }

    return visibleItems;
  }
}
