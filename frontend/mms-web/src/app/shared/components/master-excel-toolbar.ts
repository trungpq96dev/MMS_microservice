import { Component, ElementRef, EventEmitter, Input, Output, ViewChild, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { toApiError } from '../../core/services/api-error';
import { MasterExcelMigrated } from '../../core/migration/migrated-features';
import { LookupsService } from '../../core/services/lookups.service';
import { MasterExcelEntity, MasterExcelService } from '../../core/services/master-excel.service';
import { NotificationService } from '../../core/services/notification.service';
import { MasterImportResultDialog } from './master-import-result-dialog';

/**
 * Shared Export Excel & Import Excel toolbar for all 8 Master Data screens.
 * The exported file uses the exact column layout expected on import so users can edit/add rows and re-import directly.
 */
@Component({
  selector: 'app-master-excel-toolbar',
  imports: [MatButtonModule, MatIconModule, MatTooltipModule, MatDialogModule],
  template: `
    <div class="excel-actions">
      @if (migrated && canExport) {
        <button
          mat-stroked-button
          type="button"
          (click)="onExport()"
          [disabled]="exporting() || importing()"
          matTooltip="Export to Excel (.xlsx) — can be edited directly and re-imported as a template"
        >
          <mat-icon>download</mat-icon>
          {{ exporting() ? 'Exporting…' : 'Export Excel' }}
        </button>
      }

      @if (migrated && canImport) {
        <button
          mat-stroked-button
          color="primary"
          type="button"
          (click)="fileInput.click()"
          [disabled]="exporting() || importing()"
          matTooltip="Import from Excel (.xlsx) matching the Export format: existing codes are updated, new codes are created"
        >
          <mat-icon>upload</mat-icon>
          {{ importing() ? 'Importing…' : 'Import Excel' }}
        </button>

        <input
          #fileInput
          type="file"
          accept=".xlsx"
          hidden
          (change)="onFileSelected($event)"
        />
      }
    </div>
  `,
  styles: `
    .excel-actions {
      display: inline-flex;
      align-items: center;
      gap: 8px;
      flex-wrap: wrap;
    }
  `,
})
export class MasterExcelToolbarComponent {
  private readonly excel = inject(MasterExcelService);
  private readonly lookups = inject(LookupsService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);

  @Input({ required: true }) entity!: MasterExcelEntity;
  @Input() canImport = false;
  @Input() canExport = true;
  @Output() imported = new EventEmitter<void>();

  @ViewChild('fileInput') fileInput?: ElementRef<HTMLInputElement>;

  readonly migrated = MasterExcelMigrated;
  readonly exporting = signal(false);
  readonly importing = signal(false);

  onExport(): void {
    if (this.exporting()) {
      return;
    }
    this.exporting.set(true);

    this.excel.export(this.entity).subscribe({
      next: (resp) => {
        this.exporting.set(false);
        const blob = resp.body;
        if (!blob) {
          return;
        }
        const fileName = this.extractFileName(resp.headers.get('content-disposition'))
          ?? `master_${this.entity}.xlsx`;
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        a.click();
        URL.revokeObjectURL(url);
        this.notifications.success(`Exported ${fileName}.`);
      },
      error: (err: unknown) => {
        this.exporting.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file || this.importing()) {
      return;
    }

    this.importing.set(true);
    this.excel.import(this.entity, file).subscribe({
      next: (res) => {
        this.importing.set(false);
        this.refreshRelatedLookups();
        this.dialog.open(MasterImportResultDialog, {
          data: res,
          width: '560px',
          maxWidth: '95vw',
        });
        if (res.createdCount > 0 || res.updatedCount > 0) {
          this.imported.emit();
        }
      },
      error: (err: unknown) => {
        this.importing.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  private refreshRelatedLookups(): void {
    switch (this.entity) {
      case 'categories':
        this.lookups.refreshCategories();
        break;
      case 'uoms':
        this.lookups.refreshUnits();
        break;
      case 'suppliers':
        this.lookups.refreshSuppliers();
        break;
      case 'roles':
        this.lookups.refreshRoles();
        break;
    }
  }

  private extractFileName(disposition: string | null): string | null {
    if (!disposition) {
      return null;
    }
    const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
    if (utf8Match?.[1]) {
      return decodeURIComponent(utf8Match[1]);
    }
    const plainMatch = /filename="?([^";]+)"?/i.exec(disposition);
    return plainMatch?.[1] ?? null;
  }
}
