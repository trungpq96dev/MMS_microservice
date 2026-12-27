import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';

/** Toast notifications in the corner of the screen, automatically appending the affected row count from X-Affected-Rows. */
@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly snackBar = inject(MatSnackBar);

  private lastAffectedRows: number | null = null;
  private lastAffectedAt = 0;

  setLastAffectedRows(count: number): void {
    this.lastAffectedRows = count;
    this.lastAffectedAt = Date.now();
  }

  success(message: string): void {
    const affected = this.consumeRecentAffectedRows();
    const display =
      affected !== null &&
      !message.toLowerCase().includes('record') &&
      !message.toLowerCase().includes('row')
        ? `${message.replace(/\.$/, '')} (${affected} ${affected === 1 ? 'record' : 'records'} affected).`
        : message;

    this.snackBar.open(display, 'Close', {
      duration: 4500,
      panelClass: 'snack-success',
      horizontalPosition: 'end',
      verticalPosition: 'top',
    });
  }

  /** Action succeeded with important details to review; displayed longer than success. */
  warning(message: string): void {
    this.lastAffectedRows = null;
    this.snackBar.open(message, 'Close', {
      duration: 6000,
      panelClass: 'snack-warning',
      horizontalPosition: 'end',
      verticalPosition: 'top',
    });
  }

  error(message: string): void {
    this.lastAffectedRows = null;
    this.snackBar.open(message, 'Close', {
      duration: 6000,
      panelClass: 'snack-error',
      horizontalPosition: 'end',
      verticalPosition: 'top',
    });
  }

  private consumeRecentAffectedRows(): number | null {
    const count = this.lastAffectedRows;
    const fresh = Date.now() - this.lastAffectedAt <= 2500;
    this.lastAffectedRows = null;
    return fresh && count !== null && count > 0 ? count : null;
  }
}
