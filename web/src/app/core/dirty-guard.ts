import { inject } from '@angular/core';
import { CanDeactivateFn } from '@angular/router';
import { StudioFeedbackService } from './studio-feedback.service';

export interface HasDirtyState {
  isDirty(): boolean;
}

export const unsavedChangesGuard: CanDeactivateFn<HasDirtyState> = async (component) => {
  if (!component?.isDirty?.()) return true;
  const fb = inject(StudioFeedbackService);
  return fb.confirm({
    title: 'Unsaved Changes',
    message: 'You have unsaved changes. Discard them and leave this page?',
    confirmLabel: 'Discard & Leave',
    danger: true,
  });
};
