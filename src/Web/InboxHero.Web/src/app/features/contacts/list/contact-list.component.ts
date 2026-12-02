import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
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
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { loadPaginatedIntoSignals } from '../../../shared/utils/pagination.util';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { ContactFormDialogComponent } from '../form/contact-form-dialog.component';
import { ContactSchemaDialogComponent } from '../schema-dialog/contact-schema-dialog.component';
import { ContactCsvImportDialogComponent } from '../import-dialog/contact-csv-import-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { ExportRunnerService } from '../../../shared/exports/export-runner.service';

@Component({
  selector: 'app-contact-list',
  standalone: true,
  imports: [
    DatePipe,
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './contact-list.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './contact-list.component.scss'
})
export class ContactListComponent implements OnInit {
  private contactsService = inject(ContactsService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private exportRunner = inject(ExportRunnerService);
  private destroyRef = inject(DestroyRef);

  contacts = signal<Contact[]>([]);
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  displayedColumns = ['name', 'email', 'company', 'phoneNumber', 'createdAt', 'actions'];

  ngOnInit(): void {
    this.loadContacts();
  }

  loadContacts(): void {
    loadPaginatedIntoSignals(
      this.contactsService.getContacts(this.currentPage(), this.pageSize()),
      this.destroyRef,
      {
        items: this.contacts,
        totalItems: this.totalItems,
        totalPages: this.totalPages,
        isLoading: this.isLoading
      }
    );
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadContacts();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
    this.currentPage.set(1);
    this.loadContacts();
  }

  openSchemaDialog(): void {
    const dialogRef = this.dialog.open(ContactSchemaDialogComponent, {
      width: '720px'
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.notifications.success('Custom fields schema saved successfully');
      }
    });
  }

  openImportDialog(): void {
    const dialogRef = this.dialog.open(ContactCsvImportDialogComponent, {
      width: '920px',
      maxWidth: '96vw'
    });

    dialogRef.afterClosed().subscribe(imported => {
      if (imported) {
        this.loadContacts();
        this.notifications.success('CSV contact import finished');
      }
    });
  }

  exportContactsCsv(): void {
    this.exportRunner.startExport({
      startUrl: '/api/contacts/export/csv',
      streamUrlForJob: jobId => `/api/contacts/exports/${jobId}/stream`,
      title: 'Export Contacts (CSV)'
    });
  }

  openCreateDialog(): void {
    const dialogRef = this.dialog.open(ContactFormDialogComponent, {
      width: '540px',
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
      width: '540px',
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
}
