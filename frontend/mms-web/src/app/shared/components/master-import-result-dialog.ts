import { Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MasterImportResult } from '../../core/services/master-excel.service';

@Component({
  selector: 'app-master-import-result-dialog',
  imports: [MatDialogModule, MatButtonModule, MatIconModule],
  template: `
    <h2 mat-dialog-title class="title">
      <mat-icon [class.ok]="data.failedCount === 0" [class.warn]="data.failedCount > 0">
        {{ data.failedCount === 0 ? 'check_circle' : 'warning' }}
      </mat-icon>
      <span>Excel Import Results</span>
    </h2>

    <mat-dialog-content>
      @if (data.importBatchId) {
        <div class="batch-meta">
          <span>Batch GUID (Staging → MERGE):</span>
          <code>{{ data.importBatchId }}</code>
        </div>
      }

      <div class="stats">
        <div class="stat">
          <div class="stat__value">{{ data.totalRows }}</div>
          <div class="stat__label">Total Rows</div>
        </div>
        <div class="stat stat--create">
          <div class="stat__value">+{{ data.createdCount }}</div>
          <div class="stat__label">Created</div>
        </div>
        <div class="stat stat--update">
          <div class="stat__value">{{ data.updatedCount }}</div>
          <div class="stat__label">Updated</div>
        </div>
        <div class="stat stat--error">
          <div class="stat__value">{{ data.failedCount }}</div>
          <div class="stat__label">Errors</div>
        </div>
      </div>

      @if (data.errors.length > 0) {
        <div class="errors">
          <div class="errors__title">Error details (all other valid rows were still saved):</div>
          <table class="err-table">
            <thead>
              <tr>
                <th>Excel Row</th>
                <th>Code</th>
                <th>Reason</th>
              </tr>
            </thead>
            <tbody>
              @for (err of data.errors; track err.rowNumber + '-' + err.message) {
                <tr>
                  <td><strong>{{ err.rowNumber }}</strong></td>
                  <td><code>{{ err.key ?? '—' }}</code></td>
                  <td>{{ err.message }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
        <p class="all-ok">
          All rows are valid and were merged successfully
          ({{ data.affectedRows ?? (data.createdCount + data.updatedCount) }} records affected).
        </p>
      }
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      <button mat-flat-button color="primary" mat-dialog-close>Close</button>
    </mat-dialog-actions>
  `,
  styles: `
    .title {
      display: flex;
      align-items: center;
      gap: 8px;
    }
    .batch-meta {
      display: flex;
      align-items: center;
      flex-wrap: wrap;
      gap: 6px;
      margin-bottom: 12px;
      padding: 6px 10px;
      border-radius: 8px;
      background: #eff6ff;
      color: #1e40af;
      font-size: 12px;
      code {
        font-family: 'Cascadia Mono', Consolas, monospace;
        font-weight: 600;
      }
    }
    .ok { color: #16a34a; }
    .warn { color: #d97706; }
    .stats {
      display: grid;
      grid-template-columns: repeat(4, minmax(90px, 1fr));
      gap: 12px;
      margin-bottom: 16px;
    }
    .stat {
      padding: 12px;
      border-radius: 10px;
      background: #f8fafc;
      border: 1px solid #e2e8f0;
      text-align: center;
    }
    .stat__value {
      font-size: 22px;
      font-weight: 700;
      color: #0f172a;
    }
    .stat--create .stat__value { color: #15803d; }
    .stat--update .stat__value { color: #1d4ed8; }
    .stat--error .stat__value { color: #b91c1c; }
    .stat__label {
      font-size: 12px;
      color: #64748b;
      margin-top: 2px;
    }
    .errors__title {
      font-weight: 600;
      margin-bottom: 8px;
      color: #991b1b;
      font-size: 13px;
    }
    .err-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 13px;
    }
    .err-table th, .err-table td {
      border: 1px solid #e2e8f0;
      padding: 6px 10px;
      text-align: left;
    }
    .err-table th {
      background: #f8fafc;
      font-weight: 600;
    }
    .all-ok {
      margin: 0;
      color: #166534;
      font-size: 14px;
    }
  `,
})
export class MasterImportResultDialog {
  readonly data = inject<MasterImportResult>(MAT_DIALOG_DATA);
}
