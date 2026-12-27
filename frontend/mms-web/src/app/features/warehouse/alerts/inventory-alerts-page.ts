import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTabsModule } from '@angular/material/tabs';
import { environment } from '../../../../environments/environment';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';

interface ExpiryAlert {
  lotId: number;
  lotNumber: string;
  materialCode: string;
  materialName: string;
  uomCode: string;
  pickingStrategy: string;
  warehouseCode: string;
  binCode: string | null;
  receiptDate: string;
  expiryDate: string;
  daysRemaining: number;
  availableQuantity: number;
  alertLevel: string;
}

interface AgingStock {
  lotId: number;
  lotNumber: string;
  materialCode: string;
  materialName: string;
  uomCode: string;
  warehouseCode: string;
  binCode: string | null;
  receiptDate: string;
  ageDays: number;
  ageBucket: string;
  onHandQuantity: number;
  stockValue: number;
}

@Component({
  selector: 'app-inventory-alerts-page',
  imports: [
    DatePipe,
    DecimalPipe,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
    MatTabsModule,
  ],
  template: `
    <div class="page">
      <div class="page__header">
        <div>
          <h1 class="page__title">Expiry &amp; Aging Alerts</h1>
          <p class="page__subtitle">
            Monitor FEFO expiring/expired lots and slow-moving inventory age buckets across warehouses.
          </p>
        </div>
        <button mat-stroked-button type="button" (click)="load()" [disabled]="loading()">
          <mat-icon>refresh</mat-icon>
          Refresh
        </button>
      </div>

      @if (loading()) {
        <mat-progress-bar mode="indeterminate" />
      }

      <mat-card appearance="outlined">
        <mat-tab-group>
          <mat-tab [label]="'Expiring / Expired (' + expiryRows().length + ')'">
            <div style="overflow-x:auto;">
              <table class="tbl">
                <thead>
                  <tr>
                    <th>Lot #</th>
                    <th>Material</th>
                    <th>Strategy</th>
                    <th>Warehouse / Bin</th>
                    <th>Expiry Date</th>
                    <th class="num">Days Left</th>
                    <th class="num">Available Qty</th>
                    <th>Alert</th>
                  </tr>
                </thead>
                <tbody>
                  @for (row of expiryRows(); track row.lotId) {
                    <tr>
                      <td class="mono">{{ row.lotNumber }}</td>
                      <td>
                        <div class="mono">{{ row.materialCode }}</div>
                        <div class="muted">{{ row.materialName }} ({{ row.uomCode }})</div>
                      </td>
                      <td><span class="badge">{{ row.pickingStrategy }}</span></td>
                      <td class="mono">{{ row.warehouseCode }} / {{ row.binCode || '—' }}</td>
                      <td>{{ row.expiryDate | date: 'dd/MM/yyyy' }}</td>
                      <td class="num"><strong>{{ row.daysRemaining }}</strong></td>
                      <td class="num">{{ row.availableQuantity | number: '1.0-2' }}</td>
                      <td>
                        <span class="badge" [class.badge--err]="row.alertLevel === 'Expired'" [class.badge--warn]="row.alertLevel === 'ExpiringSoon'">
                          {{ row.alertLevel }}
                        </span>
                      </td>
                    </tr>
                  } @empty {
                    <tr>
                      <td colspan="8" style="text-align:center;padding:32px;color:#64748b;">
                        No expired or expiring lots within 30 days.
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </mat-tab>

          <mat-tab [label]="'Aging Stock (' + agingRows().length + ')'">
            <div style="overflow-x:auto;">
              <table class="tbl">
                <thead>
                  <tr>
                    <th>Lot #</th>
                    <th>Material</th>
                    <th>Warehouse / Bin</th>
                    <th>Receipt Date</th>
                    <th class="num">Age (Days)</th>
                    <th>Bucket</th>
                    <th class="num">On-Hand Qty</th>
                    <th class="num">Stock Value</th>
                  </tr>
                </thead>
                <tbody>
                  @for (row of agingRows(); track row.lotId) {
                    <tr>
                      <td class="mono">{{ row.lotNumber }}</td>
                      <td>
                        <div class="mono">{{ row.materialCode }}</div>
                        <div class="muted">{{ row.materialName }} ({{ row.uomCode }})</div>
                      </td>
                      <td class="mono">{{ row.warehouseCode }} / {{ row.binCode || '—' }}</td>
                      <td>{{ row.receiptDate | date: 'dd/MM/yyyy' }}</td>
                      <td class="num"><strong>{{ row.ageDays }}</strong></td>
                      <td>
                        <span class="badge" [class.badge--err]="row.ageBucket === '>90 days'" [class.badge--warn]="row.ageBucket === '61-90 days'">
                          {{ row.ageBucket }}
                        </span>
                      </td>
                      <td class="num">{{ row.onHandQuantity | number: '1.0-2' }}</td>
                      <td class="num">{{ row.stockValue | number: '1.0-0' }} ₫</td>
                    </tr>
                  } @empty {
                    <tr>
                      <td colspan="8" style="text-align:center;padding:32px;color:#64748b;">
                        No inventory lots with positive balance.
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </mat-tab>
        </mat-tab-group>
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
    .badge { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 600; background: #e2e8f0; color: #334155; }
    .badge--warn { background: #fef3c7; color: #92400e; }
    .badge--err { background: #fee2e2; color: #991b1b; }
  `,
})
export class InventoryAlertsPage {
  private readonly http = inject(HttpClient);
  private readonly notifications = inject(NotificationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/inventory-alerts`;

  protected readonly loading = signal(false);
  protected readonly expiryRows = signal<ExpiryAlert[]>([]);
  protected readonly agingRows = signal<AgingStock[]>([]);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.http.get<ExpiryAlert[]>(`${this.baseUrl}/expiry?daysAhead=30`).subscribe({
      next: (data) => this.expiryRows.set(data),
      error: (err) => this.notifications.error(toApiError(err).message),
    });
    this.http.get<AgingStock[]>(`${this.baseUrl}/aging`).subscribe({
      next: (data) => {
        this.agingRows.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        this.notifications.error(toApiError(err).message);
        this.loading.set(false);
      },
    });
  }
}
