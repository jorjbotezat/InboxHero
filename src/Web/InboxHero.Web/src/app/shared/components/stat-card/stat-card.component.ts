import { Component, input, ChangeDetectionStrategy } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';

@Component({
  selector: 'app-stat-card',
  standalone: true,
  imports: [MatCardModule, MatIconModule, MatChipsModule],
  templateUrl: './stat-card.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './stat-card.component.scss'
})
export class StatCardComponent {
  title = input('');
  value = input<string | number>(0);
  badgeText = input('');
  badgeColor = input<'primary' | 'accent' | 'warn'>('primary');
  subtitle = input('');
  icon = input('people');
}
