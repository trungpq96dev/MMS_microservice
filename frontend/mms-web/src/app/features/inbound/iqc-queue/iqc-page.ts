import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { environment } from '../../../../environments/environment';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';

interface IqcInspection {
  id: number;
  inspectionNumber: string;
  materialCode: string;
  materialName: string;
  uomCode: string;
  packageNumber: string | null;
  warehouseCode: string;
  inspectedQty: number;
  passedQty: number;
  rejectedQty: number;
  scrapQty: number;
  status: string;
  defectReason: string | null;
  inspectorFullName: string | null;
  inspectedAt: string | null;
  createdAt: string;
}

@Component({
  selector: 'app-iqc-page',
  imports: [
    DatePipe,
    DecimalPipe,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  template: `
    <div class="page">
      <div class="page__header">
        <div>
          <h1 class="page__title">IQC Queue</h1>
          <p class="page__subtitle">
            Inspect incoming lots/packages in QC Quarantine. Passed quantities automatically create Put-away tasks; failed lots move to NG/Scrap.
          </p>
        </div>
        <button mat-stroked-button type="button" (click)="load()" [disabled]="loading()">
          <mat-icon>refresh</mat-icon>
          Refresh
        </button>
      </div>

      @if (loading() || working()) {
        <mat-progress-bar mode="indeterminate" />
      }

      <mat-card appearance="outlined">
        <mat-card-content style="overflow-x:auto;padding:0;">
          <table class="tbl">
            <thead>
              <tr>
                <th>IQC #</th>
                <th>Material</th>
                <th>Warehouse</th>
                <th>Package</th>
                <th class="num">Inspected</th>
                <th class="num">Passed</th>
                <th class="num">Rejected / Scrap</th>
                <th>Status</th>
                <th>Inspector</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.id) {
                <tr>
                  <td class="mono">{{ row.inspectionNumber }}</td>
                  <td>
                    <div class="mono">{{ row.materialCode }}</div>
                    <div class="muted">{{ row.materialName }} ({{ row.uomCode }})</div>
                  </td>
                  <td>{{ row.warehouseCode }}</td>
                  <td class="mono muted">{{ row.packageNumber || '—' }}</td>
                  <td class="num"><strong>{{ row.inspectedQty | number: '1.0-2' }}</strong></td>
                  <td class="num">{{ row.passedQty | number: '1.0-2' }}</td>
                  <td class="num">{{ row.rejectedQty + row.scrapQty | number: '1.0-2' }}</td>
                  <td><span class="badge" [class.badge--ok]="row.status === 'Passed'" [class.badge--err]="row.status === 'Failed'">{{ row.status }}</span></td>
                  <td>
                    <div>{{ row.inspectorFullName || '—' }}</div>
                    @if (row.inspectedAt) {
                      <div class="muted">{{ row.inspectedAt | date: 'dd/MM/yyyy HH:mm' }}</div>
                    }
                  </td>
                  <td>
                    @if (row.status === 'Pending' || row.status === 'InProgress') {
                      <div style="display:flex;gap:6px;">
                        <button mat-flat-button color="primary" type="button" (click)="passAll(row)" [disabled]="working()">
                          Pass All
                        </button>
                        <button mat-stroked-button color="warn" type="button" (click)="failAll(row)" [disabled]="working()">
                          Fail
                        </button>
                      </div>
                    } @else {
                      <span class="muted">Done</span>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="10" style="text-align:center;padding:32px;color:#64748b;">
                    No IQC inspections in queue.
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </mat-card-content>
      </mat-card>
    </div>
  `,
  styles: `
    .page { padding: 20px; display: flex; flex-direction: column; gap: 16px; }
    .page__header { display: flex; justify-content: space-between; align-items: flex-start; gap: 16px; flex-wrap: wrap; }
    .page__title { margin: 0; font-size: 22px; font-weight: 700; }
    .page__subtitle { margin: 4px 0 0; color: #64748b; font-size: 13px; }
    .tbl { width: 100%; border-collapse: collapse; font-size: 13px; }
    .tbl th, .tbl td { padding: 10px 12px; border-bottom: 1px solid #e2e8f0; text-align: left; }
    .tbl th { background: #f8fafc; font-weight: 600; color: #334155; }
    .num { text-align: right !important; }
    .mono { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; }
    .muted { color: #64748b; font-size: 12px; }
    .badge { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 600; background: #fef3c7; color: #92400e; }
    .badge--ok { background: #dcfce7; color: #166534; }
    .badge--err { background: #fee2e2; color: #991b1b; }
  `,
})
export class IqcPage {
  private readonly http = inject(HttpClient);
  private readonly notifications = inject(NotificationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/iqc`;

  protected readonly loading = signal(false);
  protected readonly working = signal(false);
  protected readonly rows = signal<IqcInspection[]>([]);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.http.get<IqcInspection[]>(this.baseUrl).subscribe({
      next: (data) => {
        this.rows.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        this.notifications.error(toApiError(err).message);
        this.loading.set(false);
      },
    });
  }

  protected passAll(row: IqcInspection): void {
    this.complete(row, row.inspectedQty, 0, 0, null, 'IQC passed — Put-away task created.');
  }

  protected failAll(row: IqcInspection): void {
    const reason = window.prompt(`Defect reason for ${row.inspectionNumber}?`);
    if (!reason?.trim()) return;
    this.complete(row, 0, row.inspectedQty, 0, reason.trim(), 'IQC failed — moved to NG/Scrap.');
  }

  private complete(
    row: IqcInspection,
    passedQty: number,
    rejectedQty: number,
    scrapQty: number,
    defectReason: string | null,
    msg: string,
  ): void {
    this.working.set(true);
    this.http
      .post(`${this.baseUrl}/${row.id}/complete`, { passedQty, rejectedQty, scrapQty, defectReason })
      .subscribe({
        next: () => {
          this.notifications.success(msg);
          this.working.set(false);
          this.load();
        },
        error: (err) => {
          this.notifications.error(toApiError(err).message);
          this.working.set(false);
        },
      });
  }
}
