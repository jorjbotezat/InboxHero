import { Component, computed, inject, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { MatListModule } from '@angular/material/list';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { AuthorizationService } from '../../../core/auth/authorization.service';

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
  private readonly authz = inject(AuthorizationService);

  isOpen = input(true);
  toggle = output<void>();

  private readonly allNavItems: NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/contacts', label: 'Contacts', icon: 'people' },
    { path: '/segments', label: 'Segments', icon: 'filter_list' },
    { path: '/templates', label: 'Email Templates', icon: 'description' },
    { path: '/campaigns', label: 'Campaigns', icon: 'campaign' },
    { path: '/automations', label: 'Automations', icon: 'alt_route' },
    { path: '/team', label: 'Team', icon: 'group' }
  ];

  visibleItems = computed(() => {
    const visibleItems: NavItem[] = [];

    for (const item of this.allNavItems) {
      switch (item.path) {
        case '/dashboard':
          visibleItems.push(item);
          break;
        case '/contacts':
          if (this.authz.canViewContacts()) {
            visibleItems.push(item);
          }
          break;
        case '/segments':
          if (this.authz.canViewSegments()) {
            visibleItems.push(item);
          }
          break;
        case '/templates':
          if (this.authz.canViewTemplates()) {
            visibleItems.push(item);
          }
          break;
        case '/campaigns':
          if (this.authz.canViewCampaigns()) {
            visibleItems.push(item);
          }
          break;
        case '/automations':
          if (this.authz.canViewCampaigns()) {
            visibleItems.push(item);
          }
          break;
        case '/team':
          if (this.authz.isTenantOwner() || this.authz.isPlatformAdmin()) {
            visibleItems.push(item);
          }
          break;
      }
    }

    return visibleItems;
  });

  settingsItem: NavItem = { path: '/settings', label: 'Settings', icon: 'settings' };

  onToggle(): void {
    this.toggle.emit();
  }
}
