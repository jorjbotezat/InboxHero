import { DestroyRef, WritableSignal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatDialog } from '@angular/material/dialog';
import { Observable, finalize, switchMap } from 'rxjs';
import { TemplatesService } from './templates.service';
import { EmailTemplate } from './models/template.model';
import { NotificationService } from '../../shared/services/notification.service';
import {
  ConfirmDialogComponent,
  ConfirmDialogData
} from '../../shared/components/confirm-dialog/confirm-dialog.component';

export interface TemplatePublishContext {
  templatesService: TemplatesService;
  notifications: NotificationService;
  destroyRef: DestroyRef;
  template: WritableSignal<EmailTemplate | null>;
  isSaving: WritableSignal<boolean>;
  isPublishing: WritableSignal<boolean>;
}

export function saveAndPublishTemplate(
  ctx: TemplatePublishContext,
  templateId: string,
  save$: Observable<unknown>
): void {
  save$
    .pipe(
      switchMap(() => {
        ctx.template.update(t => (t ? { ...t, hasContent: true } : null));
        return ctx.templatesService.publishTemplate(templateId);
      }),
      takeUntilDestroyed(ctx.destroyRef),
      finalize(() => {
        ctx.isSaving.set(false);
        ctx.isPublishing.set(false);
      })
    )
    .subscribe({
      next: () => {
        ctx.template.update(t => (t ? { ...t, isDraft: false, hasContent: true } : null));
        ctx.notifications.success('Template saved & published! It is now available for campaigns.');
      },
      error: () => {
        ctx.notifications.error('Failed to save and publish template.');
      }
    });
}

export function confirmAndUnpublishTemplate(
  ctx: Omit<TemplatePublishContext, 'isSaving'> & { dialog: MatDialog },
  templateId: string
): void {
  if (ctx.isPublishing()) return;

  const currentName = ctx.template()?.name ?? 'this template';
  const dialogRef = ctx.dialog.open(ConfirmDialogComponent, {
    width: '500px',
    maxWidth: '95vw',
    data: {
      title: 'Revert to Draft',
      message: `Are you sure you want to revert "${currentName}" to draft? Draft templates cannot be selected when creating new campaigns.`,
      confirmText: 'Revert to Draft',
      confirmColor: 'primary'
    } as ConfirmDialogData
  });

  dialogRef
    .afterClosed()
    .pipe(takeUntilDestroyed(ctx.destroyRef))
    .subscribe(confirmed => {
      if (!confirmed) return;

      ctx.isPublishing.set(true);
      ctx.templatesService
        .unpublishTemplate(templateId)
        .pipe(
          takeUntilDestroyed(ctx.destroyRef),
          finalize(() => ctx.isPublishing.set(false))
        )
        .subscribe({
          next: () => {
            ctx.template.update(t => (t ? { ...t, isDraft: true } : null));
            ctx.notifications.info('Template reverted to draft.');
          },
          error: () => {
            ctx.notifications.error('Failed to revert template to draft.');
          }
        });
    });
}
