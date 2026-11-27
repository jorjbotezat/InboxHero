import { WritableSignal } from '@angular/core';
import { FormGroup } from '@angular/forms';

export function tryBeginFormSubmit(form: FormGroup, isSubmitting: WritableSignal<boolean>): boolean {
  if (form.invalid || isSubmitting()) {
    form.markAllAsTouched();
    return false;
  }

  isSubmitting.set(true);
  return true;
}
