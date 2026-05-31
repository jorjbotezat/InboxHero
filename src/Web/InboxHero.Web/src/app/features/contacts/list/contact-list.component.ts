import { Component, OnInit, inject, signal, DestroyRef, computed } from '@angular/core';
import { DatePipe, CommonModule } from '@angular/common';
import { Router } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ContactsService } from '../contacts.service';
import { Contact } from '../models/contact.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { ContactFormDialogComponent } from '../form/contact-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { AuthorizationService } from '../../../core/auth/authorization.service';

@Component({
  selector: 'app-contact-list',
  standalone: true,
  imports: [
    CommonModule,
    DatePipe,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './contact-list.component.html',
  styleUrl: './contact-list.component.scss'
})
export class ContactListComponent implements OnInit {
  private readonly contactsService = inject(ContactsService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly authz = inject(AuthorizationService);
  private readonly router = inject(Router);

  contacts = signal<Contact[]>([]);
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  canManage = this.authz.canManageContacts;

  displayedColumns = computed(() => {
    const columns = ['name', 'email', 'createdAt'];
    if (this.canManage()) {
      columns.push('actions');
    }
    return columns;
  });

  ngOnInit(): void {
    this.loadContacts();
  }

  loadContacts(): void {
    this.isLoading.set(true);
    this.contactsService.getContacts(this.currentPage(), this.pageSize())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result: PaginatedResult<Contact>) => {
          this.contacts.set(result.items);
          this.totalItems.set(result.totalCount);
          this.totalPages.set(result.totalPages);
          this.isLoading.set(false);
        },
        error: () => {
          this.isLoading.set(false);
        }
      });
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadContacts();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
  }

  openCreateDialog(): void {
    const dialogRef = this.dialog.open(ContactFormDialogComponent, {
      width: '500px',
      data: { contact: null }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadContacts();
        this.notifications.success('Contact created successfully');
      }
    });
  }

  openEditDialog(contact: Contact): void {
    const dialogRef = this.dialog.open(ContactFormDialogComponent, {
      width: '500px',
      data: { contact }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadContacts();
        this.notifications.success('Contact updated successfully');
      }
    });
  }

  openDeleteDialog(contact: Contact): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '400px',
      data: {
        title: 'Delete Contact',
        message: `Are you sure you want to delete ${contact.email}? This action cannot be undone.`,
        confirmText: 'Delete',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        this.contactsService.deleteContact(contact.id).subscribe({
          next: () => {
            this.loadContacts();
            this.notifications.success('Contact deleted successfully');
          },
          error: () => {}
        });
      }
    });
  }

  getContactInitials(contact: Contact): string {
    const first = contact.firstName?.charAt(0) || '';
    const last = contact.lastName?.charAt(0) || '';
    return (first + last).toUpperCase() || contact.email.charAt(0).toUpperCase();
  }

  getContactFullName(contact: Contact): string {
    const fullName = [contact.firstName, contact.lastName].filter(Boolean).join(' ');
    return fullName || contact.email;
  }

  navigateToImport(): void {
    this.router.navigate(['/contacts/import']);
  }
}
