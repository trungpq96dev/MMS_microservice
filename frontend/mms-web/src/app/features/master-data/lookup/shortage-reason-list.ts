import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AuthService } from '../../../core/auth/auth.service';
import {
  CategoryLabels,
  ShortageReason,
  ShortageReasonScope,
} from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { ShortageReasonFormDialog } from './shortage-reason-form-dialog';

type ScopeFilter = ShortageReasonScope | 'All';
type StatusFilter = 'All' | 'Active' | 'Retired';

@Component({
  selector: 'app-shortage-reason-list',
  imports: [
    FilterBarComponent,
    FormsModule,
    MatCardModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressBarModule,
    MatDialogModule,
  ],
  template: `
    <div class="page">
      <div class="page__header">
        <div>
          <h1 class="page__title">Lookup</h1>
          <p class="page__subtitle">
            Shared lookup table: each row defines Category, Value, and Description. Other screens pull
            values by Category — Reason Picking for issuing, Reason Received for receiving.
          </p>
        </div>

        @if (canCreate()) {
          <button mat-flat-button color="primary" (click)="openDialog(null)">
            <mat-icon>add</mat-icon>
            Add Lookup
          </button>
        }
      </div>

      <app-filter-bar
        [loading]="loading()"
        (search)="applyFilters()"
        (reset)="resetFilters()"
        (refresh)="load()"
      />

      <mat-card class="table-card" appearance="outlined">
        @if (loading()) {
          <mat-progress-bar mode="indeterminate" />
        }

        <div class="table-scroll">
          <table mat-table [dataSource]="filteredRows()">
            <ng-container matColumnDef="code">
              <th mat-header-cell *matHeaderCellDef>
                <div class="col-head">
                  <span>Code</span>
                  <input
                    type="text"
                    class="col-filter"
                    placeholder="Reason code"
                    [ngModel]="draftCode()"
                    (ngModelChange)="draftCode.set($event)"
                    (keydown.enter)="applyFilters()"
                  />
                </div>
              </th>
              <td mat-cell *matCellDef="let row"><span class="code">{{ row.code }}</span></td>
            </ng-container>

            <ng-container matColumnDef="nameEn">
              <th mat-header-cell *matHeaderCellDef>
                <div class="col-head">
                  <span>Value</span>
                  <input
                    type="text"
                    class="col-filter"
                    placeholder="Value"
                    [ngModel]="draftNameEn()"
                    (ngModelChange)="draftNameEn.set($event)"
                    (keydown.enter)="applyFilters()"
                  />
                </div>
              </th>
              <td mat-cell *matCellDef="let row">{{ row.nameEn }}</td>
            </ng-container>

            <ng-container matColumnDef="nameVi">
              <th mat-header-cell *matHeaderCellDef>
                <div class="col-head">
                  <span>Description</span>
                  <input
                    type="text"
                    class="col-filter"
                    placeholder="Description"
                    [ngModel]="draftNameVi()"
                    (ngModelChange)="draftNameVi.set($event)"
                    (keydown.enter)="applyFilters()"
                  />
                </div>
              </th>
              <td mat-cell *matCellDef="let row">{{ row.nameVi }}</td>
            </ng-container>

            <ng-container matColumnDef="scope">
              <th mat-header-cell *matHeaderCellDef>
                <div class="col-head">
                  <span>Category</span>
                  <select
                    class="col-filter"
                    aria-label="Filter by category"
                    [ngModel]="scopeFilter()"
                    (ngModelChange)="scopeFilter.set($event)"
                  >
                    <option value="All">All</option>
                    <option value="Picking">Reason Picking</option>
                    <option value="Receiving">Reason Received</option>
                    <option value="Both">Reason Both</option>
                  </select>
                </div>
              </th>
              <td mat-cell *matCellDef="let row">
                <span class="scope" [class]="'scope--' + row.scope.toLowerCase()">
                  {{ categoryLabel(row.scope) }}
                </span>
              </td>
            </ng-container>

            <ng-container matColumnDef="sortOrder">
              <th mat-header-cell *matHeaderCellDef class="numeric">Order</th>
              <td mat-cell *matCellDef="let row" class="numeric">{{ row.sortOrder }}</td>
            </ng-container>

            <ng-container matColumnDef="status">
              <th mat-header-cell *matHeaderCellDef>
                <div class="col-head">
                  <span>Status</span>
                  <select
                    class="col-filter"
                    aria-label="Filter by status"
                    [ngModel]="statusFilter()"
                    (ngModelChange)="statusFilter.set($event)"
                  >
                    <option value="All">All</option>
                    <option value="Active">Active</option>
                    <option value="Retired">Retired</option>
                  </select>
                </div>
              </th>
              <td mat-cell *matCellDef="let row">
                <span class="flag" [class.flag--on]="row.isActive" [class.flag--off]="!row.isActive">
                  {{ row.isActive ? 'Active' : 'Retired' }}
                </span>
              </td>
            </ng-container>

            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef aria-label="Actions"></th>
              <td mat-cell *matCellDef="let row">
                @if (canEdit()) {
                  <button mat-icon-button (click)="openDialog(row)" matTooltip="Edit lookup">
                    <mat-icon>edit</mat-icon>
                  </button>
                  <button
                    mat-icon-button
                    (click)="toggleActive(row)"
                    [matTooltip]="row.isActive ? 'Deactivate this row' : 'Reactivate this row'"
                    [attr.aria-label]="(row.isActive ? 'Deactivate ' : 'Reactivate ') + row.nameEn"
                  >
                    <mat-icon>{{ row.isActive ? 'toggle_on' : 'toggle_off' }}</mat-icon>
                  </button>
                }
              </td>
            </ng-container>

            <tr mat-header-row *matHeaderRowDef="displayedColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: displayedColumns" [class.row--off]="!row.isActive"></tr>
          </table>
        </div>

        @if (!loading() && filteredRows().length === 0) {
          <div class="empty-state">
            <mat-icon>rule</mat-icon>
            <p>No lookup entries match the current filters.</p>
          </div>
        }
      </mat-card>

      <p class="footnote">
        Deactivated lookup entries are preserved on historical documents for auditability.
      </p>
    </div>
  `,
  styles: `
    .code {
      font-family: 'Cascadia Mono', Consolas, monospace;
      font-weight: 600;
    }
    .scope {
      padding: 3px 10px;
      border-radius: 999px;
      font-size: 12px;
      font-weight: 600;
      background: var(--mat-sys-surface-container-high);
    }
    .scope--picking {
      background: #f3e8ff;
      color: #6b21a8;
    }
    .scope--receiving {
      background: #e7f6ec;
      color: #15803d;
    }
    .scope--both {
      background: #e8f1ff;
      color: #1d4ed8;
    }
    .row--off {
      opacity: 0.55;
    }
    .footnote {
      margin: 12px 2px 0;
      font-size: 12px;
      opacity: 0.7;
    }
    .empty-state mat-icon {
      font-size: 44px;
      width: 44px;
      height: 44px;
      opacity: 0.5;
    }
  `,
})
export class ShortageReasonListPage {
  private readonly catalog = inject(MasterCatalogService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  readonly displayedColumns = ['code', 'scope', 'nameEn', 'nameVi', 'sortOrder', 'status', 'actions'];
  readonly loading = signal(true);
  readonly rows = signal<ShortageReason[]>([]);
  // Lọc ngay trên đầu từng cột, không còn thanh toggle riêng: ô chữ (Code,
  // Value, Description) giữ bản nháp và chỉ lọc khi bấm Search / Enter, còn ô
  // chọn (Category, Status) lọc ngay khi đổi vì chỉ có vài giá trị cố định.
  readonly draftCode = signal('');
  readonly draftNameEn = signal('');
  readonly draftNameVi = signal('');
  readonly fCode = signal('');
  readonly fNameEn = signal('');
  readonly fNameVi = signal('');
  readonly scopeFilter = signal<ScopeFilter>('All');
  readonly statusFilter = signal<StatusFilter>('All');

  readonly canCreate = computed(() => this.auth.hasPermission('ShortageReasons.Create'));
  readonly canEdit = computed(() => this.auth.hasPermission('ShortageReasons.Update'));

  readonly filteredRows = computed(() => {
    const code = this.fCode().trim().toLowerCase();
    const nameEn = this.fNameEn().trim().toLowerCase();
    const nameVi = this.fNameVi().trim().toLowerCase();
    const scope = this.scopeFilter();
    const status = this.statusFilter();

    return this.rows().filter((r) => {
      if (status !== 'All' && r.isActive !== (status === 'Active')) return false;
      if (scope !== 'All' && r.scope !== scope) return false;
      return (
        (!code || r.code.toLowerCase().includes(code)) &&
        (!nameEn || r.nameEn.toLowerCase().includes(nameEn)) &&
        (!nameVi || r.nameVi.toLowerCase().includes(nameVi))
      );
    });
  });

  constructor() {
    this.load();
  }

  /**
   * Nhãn danh mục hiển thị cho người dùng. Giá trị lưu trong DB vẫn là
   * Picking / Receiving / Both vì các màn Picking, Receiving, Barcode và
   * Transfer Receiving đang gọi /api/shortage-reasons/active?scope=... để lấy
   * đúng danh mục của mình.
   */
  categoryLabel(scope: ShortageReasonScope): string {
    return CategoryLabels[scope] ?? scope;
  }

  applyFilters(): void {
    this.fCode.set(this.draftCode());
    this.fNameEn.set(this.draftNameEn());
    this.fNameVi.set(this.draftNameVi());
  }

  resetFilters(): void {
    this.draftCode.set('');
    this.draftNameEn.set('');
    this.draftNameVi.set('');
    this.fCode.set('');
    this.fNameEn.set('');
    this.fNameVi.set('');
    this.scopeFilter.set('All');
    this.statusFilter.set('All');
  }

  openDialog(reason: ShortageReason | null): void {
    this.dialog
      .open(ShortageReasonFormDialog, { data: reason, autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) this.load();
      });
  }

  /** Bật / tắt nhanh một lý do mà không cần mở form. */
  toggleActive(row: ShortageReason): void {
    this.catalog
      .updateShortageReason(row.id, {
        nameEn: row.nameEn,
        nameVi: row.nameVi,
        scope: row.scope,
        sortOrder: row.sortOrder,
        isActive: !row.isActive,
      })
      .subscribe({
        next: () => {
          this.notifications.success(
            row.isActive ? `Deactivated lookup ${row.code}.` : `Reactivated lookup ${row.code}.`,
          );
          this.load();
        },
        error: (err: unknown) => this.notifications.error(toApiError(err).message),
      });
  }

  load(): void {
    this.loading.set(true);
    this.catalog.listShortageReasons().subscribe({
      next: (list) => {
        this.rows.set(list);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }
}
