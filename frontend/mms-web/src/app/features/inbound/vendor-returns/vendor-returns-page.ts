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

interface VendorReturnItem {
  id: number;
  returnNumber: string;
  supplierCode: string;
  supplierName: string;
  warehouseCode: string;
  status: string;
  reason: string;
  totalQuantity: number;
  totalAmount: number;
  createdByFullName: string;
  approvedByFullName: string | null;
  createdAt: string;
}

@Component({
  selector: 'app-vendor-returns-page',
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
          <h1 class="page__title">Vendor Returns (RTV)</h1>
          <p class="page__subtitle">
            Track defective/rejected materials returned to suppliers from NG/Scrap holding areas.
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
                <th>RTV #</th>
                <th>Supplier</th>
                <th>Warehouse</th>
                <th>Reason</th>
                <th class="num">Total Qty</th>
                <th class="num">Total Amount</th>
                <th>Status</th>
                <th>Created</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.id) {
                <tr>
                  <td class="mono">{{ row.returnNumber }}</td>
                  <td>
                    <div class="mono">{{ row.supplierCode }}</div>
                    <div class="muted">{{ row.supplierName }}</div>
                  </td>
                  <td>{{ row.warehouseCode }}</td>
                  <td>{{ row.reason }}</td>
                  <td class="num"><strong>{{ row.totalQuantity | number: '1.0-2' }}</strong></td>
                  <td class="num">{{ row.totalAmount | number: '1.0-0' }} ₫</td>
                  <td>
                    <span
                      class="badge"
                      [class.badge--ok]="row.status === 'Completed' || row.status === 'Approved'"
                      [class.badge--err]="row.status === 'Cancelled'"
                    >{{ row.status }}</span>
                  </td>
                  <td>
                    <div>{{ row.createdByFullName }}</div>
                    <div class="muted">{{ row.createdAt | date: 'dd/MM/yyyy HH:mm' }}</div>
                  </td>
                  <td>
                    <div style="display:flex;gap:6px;">
                      @if (row.status === 'Draft') {
                        <button mat-flat-button color="primary" type="button" (click)="action(row, 'approve')" [disabled]="working()">Approve</button>
                        <button mat-stroked-button color="warn" type="button" (click)="action(row, 'cancel')" [disabled]="working()">Cancel</button>
                      } @else if (row.status === 'Approved') {
                        <button mat-flat-button color="primary" type="button" (click)="action(row, 'dispatch')" [disabled]="working()">Dispatch</button>
                      } @else if (row.status === 'Dispatched') {
                        <button mat-flat-button color="primary" type="button" (click)="action(row, 'complete')" [disabled]="working()">Complete</button>
                      } @else {
                        <span class="muted">—</span>
                      }
                    </div>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="9" style="text-align:center;padding:32px;color:#64748b;">
                    No Vendor Returns (RTV) found.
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
export class VendorReturnsPage {
  private readonly http = inject(HttpClient);
  private readonly notifications = inject(NotificationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/vendor-returns`;

  protected readonly loading = signal(false);
  protected readonly working = signal(false);
  protected readonly rows = signal<VendorReturnItem[]>([]);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.http.get<VendorReturnItem[]>(this.baseUrl).subscribe({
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

  protected action(row: VendorReturnItem, verb: 'approve' | 'dispatch' | 'complete' | 'cancel'): void {
    this.working.set(true);
    this.http.post(`${this.baseUrl}/${row.id}/${verb}`, {}).subscribe({
      next: () => {
        this.notifications.success(`RTV ${row.returnNumber}: ${verb} succeeded.`);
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
