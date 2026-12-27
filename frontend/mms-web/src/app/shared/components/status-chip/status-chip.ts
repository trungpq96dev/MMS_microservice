import { Component, computed, input } from '@angular/core';
import { ApprovalStatus, ApprovalStatusInfo } from '../../../core/models/issue-request.models';

/** Displays an approval status chip with its localized label and tone color. */
@Component({
  selector: 'app-status-chip',
  template: `<span class="chip" [class]="'chip--' + info().tone">{{ info().label }}</span>`,
  styles: `
    .chip {
      display: inline-block;
      padding: 3px 12px;
      border-radius: 999px;
      font-size: 12px;
      font-weight: 500;
      white-space: nowrap;
    }
    .chip--neutral {
      background: var(--mat-sys-surface-container-high);
      color: var(--mat-sys-on-surface-variant);
    }
    .chip--pending {
      background: var(--mat-sys-tertiary-container);
      color: var(--mat-sys-on-tertiary-container);
    }
    .chip--ok {
      background: var(--mat-sys-primary-container);
      color: var(--mat-sys-on-primary-container);
    }
    .chip--bad {
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }
  `,
})
export class StatusChip {
  readonly status = input.required<ApprovalStatus>();

  readonly info = computed(
    () => ApprovalStatusInfo[this.status()] ?? { label: this.status(), tone: 'neutral' as const },
  );
}
