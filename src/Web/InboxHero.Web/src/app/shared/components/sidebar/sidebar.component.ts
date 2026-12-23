import { Component, inject, input, output, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { MatListModule } from '@angular/material/list';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { ThemeService } from '../../services/theme.service';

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
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './sidebar.component.scss'
})
export class SidebarComponent {
  protected readonly themeService = inject(ThemeService);

  isOpen = input(true);
  sidebarToggle = output<void>();

  navItems: NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/contacts', label: 'Contacts', icon: 'people' },
    { path: '/segments', label: 'Segments', icon: 'filter_list' },
    { path: '/templates', label: 'Email Templates', icon: 'description' },
    { path: '/campaigns', label: 'Campaigns', icon: 'campaign' },
    { path: '/journeys', label: 'Journeys', icon: 'account_tree' },
    { path: '/team', label: 'Team', icon: 'group' }
  ];

  settingsItem: NavItem = { path: '/settings', label: 'Settings', icon: 'settings' };

  onToggle(): void {
    this.sidebarToggle.emit();
  }

  onToggleTheme(): void {
    this.themeService.toggle();
  }
}
