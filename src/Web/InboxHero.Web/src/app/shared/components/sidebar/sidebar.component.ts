import { Component, Input, Output, EventEmitter } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { MatListModule } from '@angular/material/list';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';

interface NavItem {
  path: string;
  label: string;
  icon: string;
}

@Component({
  selector: 'app-sidebar',
  standalone: true,
  imports: [
    CommonModule,
    RouterModule,
    MatListModule,
    MatIconModule,
    MatButtonModule,
    MatDividerModule
  ],
  templateUrl: './sidebar.component.html',
  styleUrl: './sidebar.component.scss'
})
export class SidebarComponent {
  @Input() isOpen = true;
  @Output() toggle = new EventEmitter<void>();

  navItems: NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/contacts', label: 'Contacts', icon: 'people' },
    { path: '/segments', label: 'Segments', icon: 'filter_list' },
    { path: '/templates', label: 'Email Templates', icon: 'description' },
    { path: '/campaigns', label: 'Campaigns', icon: 'campaign' }
  ];

  settingsItem: NavItem = { path: '/settings', label: 'Settings', icon: 'settings' };

  onToggle(): void {
    this.toggle.emit();
  }
}
