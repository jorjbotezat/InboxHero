import { Component, computed, inject, input, output } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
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
  private authService = inject(AuthService);
  private router = inject(Router);

  isOpen = input(true);
  toggle = output<void>();

  isPlatformAdmin = computed(() => this.authService.hasRole('PlatformAdmin'));

  navItems: NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/contacts', label: 'Contacts', icon: 'people' },
    { path: '/segments', label: 'Segments', icon: 'filter_list' },
    { path: '/templates', label: 'Email Templates', icon: 'description' },
    { path: '/campaigns', label: 'Campaigns', icon: 'campaign' },
    { path: '/team', label: 'Team', icon: 'group' }
  ];

  settingsItem: NavItem = { path: '/settings', label: 'Settings', icon: 'settings' };

  onToggle(): void {
    this.toggle.emit();
  }

  switchTenant(): void {
    this.router.navigate(['/select-tenant']);
  }
}
