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
import { UnitOfMeasureMaster } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';
import { MasterExcelToolbarComponent } from '../../../shared/components/master-excel-toolbar';
import { UomFormDialog } from './uom-form-dialog';
import { FilterBarComponent } from '../../../shared/components/filter-bar';

@Component({
  selector: 'app-uom-list',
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
    MasterExcelToolbarComponent,
  ],
  template: `
    <div class="page">
      <div class="page__header">
        <div>
          <h1 class="page__title">Units of Measure</h1>
          <p class="page__subtitle">
            Define measurement units and decimal precision for inbound, outbound, and stock count transactions.
          </p>
        </div>

        <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap;">
          <app-master-excel-toolbar entity="uoms" [canImport]="canEdit()" (imported)="load()" />
          @if (canEdit()) {
            <button mat-flat-button color="primary" (click)="openDialog(null)">
              <mat-icon>add</mat-icon>
              Add UOM
            </button>
          }
        </div>
      </div>

      <app-filter-bar [loading]="loading()" (search)="applyFilters()" (reset)="resetFilters()" (refresh)="load()">
      </app-filter-bar>

      <mat-card class="table-card" appearance="outlined">
        @if (loading()) {
          <mat-progress-bar mode="indeterminate" />
        }

        <div class="table-scroll">
          <table mat-table [dataSource]="filteredRows()">
            <ng-container matColumnDef="code">
              <th mat-header-cell *matHeaderCellDef>
                <div class="col-head">
                  <span>UOM Code</span>
                  <input
                    type="text"
                    class="col-filter"
                    placeholder="Unit code"
                    [ngModel]="draftCode()"
                    (ngModelChange)="draftCode.set($event)"
                    (keydown.enter)="applyFilters()"
                  />
                </div>
              </th>
              <td mat-cell *matCellDef="let row"><span class="code">{{ row.code }}</span></td>
            </ng-container>

            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>
                <div class="col-head">
                  <span>Unit Name</span>
                  <input
                    type="text"
                    class="col-filter"
                    placeholder="Unit name"
                    [ngModel]="draftName()"
                    (ngModelChange)="draftName.set($event)"
                    (keydown.enter)="applyFilters()"
                  />
                </div>
              </th>
              <td mat-cell *matCellDef="let row">{{ row.name }}</td>
            </ng-container>

            <ng-container matColumnDef="decimalPlaces">
              <th mat-header-cell *matHeaderCellDef class="numeric">Decimals</th>
              <td mat-cell *matCellDef="let row" class="numeric">{{ row.decimalPlaces }}</td>
            </ng-container>

            <ng-container matColumnDef="materialCount">
              <th mat-header-cell *matHeaderCellDef class="numeric">Materials</th>
              <td mat-cell *matCellDef="let row" class="numeric">{{ row.materialCount }}</td>
            </ng-container>

            <ng-container matColumnDef="status">
              <th mat-header-cell *matHeaderCellDef>Status</th>
              <td mat-cell *matCellDef="let row">
                <span class="flag" [class.flag--on]="row.isActive" [class.flag--off]="!row.isActive">
                  {{ row.isActive ? 'Active' : 'Inactive' }}
                </span>
              </td>
            </ng-container>

            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef aria-label="Actions"></th>
              <td mat-cell *matCellDef="let row">
                @if (canEdit()) {
                  <button mat-icon-button (click)="openDialog(row)" matTooltip="Edit UOM">
                    <mat-icon>edit</mat-icon>
                  </button>
                }
              </td>
            </ng-container>

            <tr mat-header-row *matHeaderRowDef="displayedColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: displayedColumns"></tr>
          </table>
        </div>

        @if (!loading() && filteredRows().length === 0) {
          <div class="empty-state">
            <mat-icon>straighten</mat-icon>
            <p>No units of measure match the current filter.</p>
          </div>
        }
      </mat-card>
    </div>
  `,
  styles: `
    .filter--search {
      min-width: 300px;
      max-width: 440px;
      width: 100%;
    }
    .code {
      font-family: 'Cascadia Mono', Consolas, monospace;
      font-weight: 600;
    }
    .empty-state mat-icon {
      font-size: 44px;
      width: 44px;
      height: 44px;
      opacity: 0.5;
    }
  `,
})
export class UomListPage {
  private readonly catalog = inject(MasterCatalogService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  readonly displayedColumns = ['code', 'name', 'decimalPlaces', 'materialCount', 'status', 'actions'];
  readonly loading = signal(true);
  readonly rows = signal<UnitOfMeasureMaster[]>([]);
  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi dò
  // qua mọi cột nên không trả lời được "mã nào", "tên nào". Bản nháp giữ riêng
  // để chỉ lọc khi bấm Search / Enter.
  readonly draftCode = signal('');
  readonly draftName = signal('');
  readonly fCode = signal('');
  readonly fName = signal('');
  /**
   * E36: nút theo QUYỀN, không theo tên role.
   *
   * Gắn cứng `hasRole(Admin)` làm mọi chỉnh sửa ở System -> Roles thành vô
   * nghĩa: cấp quyền cho một role khác thì nút vẫn ẩn, còn ẩn nút không phải
   * là phân quyền — backend mới là chỗ chặn thật.
   */
  readonly canEdit = computed(() => this.auth.hasPermission('Uoms.Create'));

  readonly filteredRows = computed(() => {
    const code = this.fCode().trim().toLowerCase();
    const name = this.fName().trim().toLowerCase();
    if (!code && !name) return this.rows();
    return this.rows().filter(
      (r) =>
        (!code || r.code.toLowerCase().includes(code)) &&
        (!name || r.name.toLowerCase().includes(name)),
    );
  });

  constructor() {
    this.load();
  }

  applyFilters(): void {
    this.fCode.set(this.draftCode());
    this.fName.set(this.draftName());
  }

  resetFilters(): void {
    this.draftCode.set('');
    this.draftName.set('');
    this.fCode.set('');
    this.fName.set('');
  }

  openDialog(uom: UnitOfMeasureMaster | null): void {
    this.dialog
      .open(UomFormDialog, { data: uom, autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) this.load();
      });
  }

  load(): void {
    this.loading.set(true);
    this.catalog.listUnits().subscribe({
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
