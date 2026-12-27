import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { environment } from '../../../../environments/environment';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';

interface PutAwayTask {
  id: number;
  taskNumber: string;
  materialCode: string;
  materialName: string;
  uomCode: string;
  packageNumber: string | null;
  warehouseCode: string;
  fromBinCode: string | null;
  toBinId: number | null;
  toBinCode: string | null;
  plannedQty: number;
  movedQty: number;
  status: string;
  completedByFullName: string | null;
  completedAt: string | null;
  createdAt: string;
}

@Component({
  selector: 'app-putaway-page',
  imports: [
    DatePipe,
    DecimalPipe,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  template: `
    <div class="page">
      <div class="page__header">
        <div>
          <h1 class="page__title">Put-away Tasks</h1>
          <p class="page__subtitle">
            Move IQC-passed lots/packages from Receiving / Quarantine to their assigned Storage Bins.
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
                <th>Task #</th>
                <th>Material</th>
                <th>Warehouse</th>
                <th>Package</th>
                <th>From → To Bin</th>
                <th class="num">Planned Qty</th>
                <th class="num">Moved Qty</th>
                <th>Status</th>
                <th>Completed By</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.id) {
                <tr>
                  <td class="mono">{{ row.taskNumber }}</td>
                  <td>
                    <div class="mono">{{ row.materialCode }}</div>
                    <div class="muted">{{ row.materialName }} ({{ row.uomCode }})</div>
                  </td>
                  <td>{{ row.warehouseCode }}</td>
                  <td class="mono muted">{{ row.packageNumber || '—' }}</td>
                  <td class="mono">{{ row.fromBinCode || 'RECV' }} → <strong>{{ row.toBinCode || '—' }}</strong></td>
                  <td class="num"><strong>{{ row.plannedQty | number: '1.0-2' }}</strong></td>
                  <td class="num">{{ row.movedQty | number: '1.0-2' }}</td>
                  <td><span class="badge" [class.badge--ok]="row.status === 'Completed'">{{ row.status }}</span></td>
                  <td>
                    <div>{{ row.completedByFullName || '—' }}</div>
                    @if (row.completedAt) {
                      <div class="muted">{{ row.completedAt | date: 'dd/MM/yyyy HH:mm' }}</div>
                    }
                  </td>
                  <td>
                    @if (row.status === 'Pending' && row.toBinId) {
                      <button mat-flat-button color="primary" type="button" (click)="confirm(row)" [disabled]="working()">
                        Confirm Put-away
                      </button>
                    } @else if (row.status === 'Completed') {
                      <span class="muted">Done</span>
                    } @else {
                      <span class="muted">No Target Bin</span>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="10" style="text-align:center;padding:32px;color:#64748b;">
                    No pending Put-away tasks.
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
  `,
})
export class PutAwayPage {
  private readonly http = inject(HttpClient);
  private readonly notifications = inject(NotificationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/putaway`;

  protected readonly loading = signal(false);
  protected readonly working = signal(false);
  protected readonly rows = signal<PutAwayTask[]>([]);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.http.get<PutAwayTask[]>(this.baseUrl).subscribe({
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

  protected confirm(row: PutAwayTask): void {
    if (!row.toBinId) return;
    this.working.set(true);
    this.http
      .post(`${this.baseUrl}/${row.id}/complete`, {
        toBinId: row.toBinId,
        movedQty: row.plannedQty,
      })
      .subscribe({
        next: () => {
          this.notifications.success(`Put-away ${row.taskNumber} completed → ${row.toBinCode}.`);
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
