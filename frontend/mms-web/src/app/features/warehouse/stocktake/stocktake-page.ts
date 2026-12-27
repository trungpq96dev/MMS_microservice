import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { environment } from '../../../../environments/environment';
import { Warehouse } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';

interface StocktakeSession {
  id: number;
  sessionNumber: string;
  warehouseCode: string;
  warehouseName: string;
  zoneCode: string | null;
  countType: string;
  status: string;
  snapshotAt: string;
  createdByFullName: string;
  totalLines: number;
  countedLines: number;
  varianceLines: number;
}

interface StocktakeLine {
  id: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  lotNumber: string | null;
  binCode: string | null;
  systemQty: number;
  countedQty: number | null;
  varianceQty: number | null;
}

interface StocktakeDetail {
  header: StocktakeSession;
  lines: StocktakeLine[];
}

@Component({
  selector: 'app-stocktake-page',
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
          <h1 class="page__title">Cycle Count / Stocktake</h1>
          <p class="page__subtitle">
            Snapshot live lot balances, record physical counts, review variances, and approve stock adjustments.
          </p>
        </div>
        <div style="display:flex;gap:8px;align-items:center;flex-wrap:wrap;">
          <select class="sel" [ngModel]="newWarehouseId()" (ngModelChange)="newWarehouseId.set(+$event)">
            @for (w of warehouses(); track w.id) {
              <option [value]="w.id">{{ w.code }} — {{ w.name }}</option>
            }
          </select>
          <button mat-flat-button color="primary" type="button" (click)="createSession()" [disabled]="working() || !newWarehouseId()">
            <mat-icon>add</mat-icon>
            New Cycle Count
          </button>
          <button mat-stroked-button type="button" (click)="load()" [disabled]="loading()">
            <mat-icon>refresh</mat-icon>
            Refresh
          </button>
        </div>
      </div>

      @if (loading() || working()) {
        <mat-progress-bar mode="indeterminate" />
      }

      <mat-card appearance="outlined">
        <mat-card-content style="overflow-x:auto;padding:0;">
          <table class="tbl">
            <thead>
              <tr>
                <th>Session #</th>
                <th>Warehouse</th>
                <th>Zone</th>
                <th>Type</th>
                <th class="num">Progress</th>
                <th class="num">Variances</th>
                <th>Status</th>
                <th>Snapshot</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (s of sessions(); track s.id) {
                <tr (click)="openDetail(s.id)" style="cursor:pointer;">
                  <td class="mono">{{ s.sessionNumber }}</td>
                  <td>{{ s.warehouseCode }} — {{ s.warehouseName }}</td>
                  <td class="mono muted">{{ s.zoneCode || 'ALL' }}</td>
                  <td>{{ s.countType }}</td>
                  <td class="num">{{ s.countedLines }} / {{ s.totalLines }}</td>
                  <td class="num" [style.color]="s.varianceLines > 0 ? '#b91c1c' : '#166534'"><strong>{{ s.varianceLines }}</strong></td>
                  <td>
                    <span class="badge" [class.badge--ok]="s.status === 'Approved'" [class.badge--err]="s.status === 'Cancelled'">
                      {{ s.status }}
                    </span>
                  </td>
                  <td class="muted">{{ s.snapshotAt | date: 'dd/MM/yyyy HH:mm' }}</td>
                  <td (click)="$event.stopPropagation()">
                    <div style="display:flex;gap:6px;">
                      @if (s.status === 'Counting') {
                        <button mat-stroked-button type="button" (click)="act(s.id, 'submit')" [disabled]="working()">Submit</button>
                      } @else if (s.status === 'PendingApproval') {
                        <button mat-flat-button color="primary" type="button" (click)="act(s.id, 'approve')" [disabled]="working()">Approve</button>
                      }
                      <button mat-button type="button" (click)="openDetail(s.id)">Details</button>
                    </div>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="9" style="text-align:center;padding:32px;color:#64748b;">
                    No stocktake sessions yet. Select a warehouse and click "New Cycle Count".
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </mat-card-content>
      </mat-card>

      @if (selected(); as d) {
        <mat-card appearance="outlined">
          <mat-card-header>
            <mat-card-title>{{ d.header.sessionNumber }} · {{ d.header.warehouseCode }} ({{ d.header.status }})</mat-card-title>
          </mat-card-header>
          <mat-card-content style="overflow-x:auto;padding-top:12px;">
            <table class="tbl">
              <thead>
                <tr>
                  <th>Bin</th>
                  <th>Material</th>
                  <th>Lot #</th>
                  <th class="num">System Qty</th>
                  <th class="num">Counted Qty</th>
                  <th class="num">Variance</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                @for (l of d.lines; track l.id) {
                  <tr>
                    <td class="mono">{{ l.binCode || '—' }}</td>
                    <td>
                      <div class="mono">{{ l.materialCode }}</div>
                      <div class="muted">{{ l.materialName }} ({{ l.uomCode }})</div>
                    </td>
                    <td class="mono muted">{{ l.lotNumber || '—' }}</td>
                    <td class="num">{{ l.systemQty | number: '1.0-2' }}</td>
                    <td class="num">
                      @if (d.header.status === 'Counting') {
                        <input type="number" class="qty-in" [ngModel]="draftCounts()[l.id] ?? l.countedQty ?? l.systemQty" (ngModelChange)="setDraft(l.id, +$event)" />
                      } @else {
                        {{ l.countedQty !== null ? (l.countedQty | number: '1.0-2') : '—' }}
                      }
                    </td>
                    <td class="num" [style.color]="(l.varianceQty ?? 0) !== 0 ? '#b91c1c' : '#64748b'">
                      <strong>{{ l.varianceQty !== null ? (l.varianceQty | number: '1.0-2') : '—' }}</strong>
                    </td>
                    <td>
                      @if (d.header.status === 'Counting') {
                        <button mat-stroked-button type="button" (click)="saveLine(l)" [disabled]="working()">Save</button>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </mat-card-content>
        </mat-card>
      }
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
    .sel { height: 36px; border: 1px solid #cbd5e1; border-radius: 6px; padding: 0 10px; background: #fff; }
    .qty-in { width: 90px; text-align: right; height: 30px; border: 1px solid #cbd5e1; border-radius: 4px; padding: 0 6px; }
    .badge { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 600; background: #fef3c7; color: #92400e; }
    .badge--ok { background: #dcfce7; color: #166534; }
    .badge--err { background: #fee2e2; color: #991b1b; }
  `,
})
export class StocktakePage {
  private readonly http = inject(HttpClient);
  private readonly org = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/stocktakes`;

  protected readonly loading = signal(false);
  protected readonly working = signal(false);
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly newWarehouseId = signal<number>(0);
  protected readonly sessions = signal<StocktakeSession[]>([]);
  protected readonly selected = signal<StocktakeDetail | null>(null);
  protected readonly draftCounts = signal<Record<number, number>>({});

  constructor() {
    this.org.searchWarehouses({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => {
        this.warehouses.set(res.items);
        if (res.items.length > 0) this.newWarehouseId.set(res.items[0].id);
      },
    });
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.http.get<StocktakeSession[]>(this.baseUrl).subscribe({
      next: (data) => {
        this.sessions.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        this.notifications.error(toApiError(err).message);
        this.loading.set(false);
      },
    });
  }

  protected createSession(): void {
    if (!this.newWarehouseId()) return;
    this.working.set(true);
    this.http
      .post<StocktakeDetail>(this.baseUrl, { warehouseId: this.newWarehouseId(), countType: 'CycleCount' })
      .subscribe({
        next: (detail) => {
          this.notifications.success(`Created stocktake ${detail.header.sessionNumber} (${detail.lines.length} lines).`);
          this.selected.set(detail);
          this.working.set(false);
          this.load();
        },
        error: (err) => {
          this.notifications.error(toApiError(err).message);
          this.working.set(false);
        },
      });
  }

  protected openDetail(id: number): void {
    this.working.set(true);
    this.http.get<StocktakeDetail>(`${this.baseUrl}/${id}`).subscribe({
      next: (detail) => {
        this.selected.set(detail);
        this.working.set(false);
      },
      error: (err) => {
        this.notifications.error(toApiError(err).message);
        this.working.set(false);
      },
    });
  }

  protected setDraft(lineId: number, val: number): void {
    this.draftCounts.update((m) => ({ ...m, [lineId]: val }));
  }

  protected saveLine(line: StocktakeLine): void {
    const qty = this.draftCounts()[line.id] ?? line.countedQty ?? line.systemQty;
    this.working.set(true);
    this.http.post(`${this.baseUrl}/lines/${line.id}/count`, { countedQty: qty }).subscribe({
      next: () => {
        this.notifications.success(`Saved count for ${line.materialCode}.`);
        const cur = this.selected();
        if (cur) this.openDetail(cur.header.id);
        this.load();
      },
      error: (err) => {
        this.notifications.error(toApiError(err).message);
        this.working.set(false);
      },
    });
  }

  protected act(id: number, verb: 'submit' | 'approve' | 'cancel'): void {
    this.working.set(true);
    this.http.post(`${this.baseUrl}/${id}/${verb}`, {}).subscribe({
      next: () => {
        this.notifications.success(`Stocktake ${verb} succeeded.`);
        this.working.set(false);
        this.load();
        if (this.selected()?.header.id === id) this.openDetail(id);
      },
      error: (err) => {
        this.notifications.error(toApiError(err).message);
        this.working.set(false);
      },
    });
  }
}
