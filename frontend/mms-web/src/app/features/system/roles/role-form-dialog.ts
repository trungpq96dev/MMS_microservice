import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AuthService } from '../../../core/auth/auth.service';
import { RoleCodes } from '../../../core/models/auth.models';
import { PermissionItem, RoleMaster } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { LookupsService } from '../../../core/services/lookups.service';
import { NotificationService } from '../../../core/services/notification.service';
import { UsersService } from '../../../core/services/users.service';

export interface RoleFormDialogData {
  role: RoleMaster | null;
  allPermissions: PermissionItem[];
}

interface MatrixRow {
  moduleGroup: string;
  menuKey: string;
  menuLabel: string;
  sortOrder: number;
  menu?: PermissionItem;
  view?: PermissionItem;
  create?: PermissionItem;
  update?: PermissionItem;
  delete?: PermissionItem;
  importPerm?: PermissionItem;
  exportPerm?: PermissionItem;
  specials: PermissionItem[];
  allCodes: string[];
}

interface MatrixGroup {
  groupName: string;
  rows: MatrixRow[];
}

@Component({
  selector: 'app-role-form-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSlideToggleModule,
    MatCheckboxModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
    MatTooltipModule,
  ],
  template: `
    <h2 mat-dialog-title class="dialog-head">
      <mat-icon color="primary">admin_panel_settings</mat-icon>
      @if (isEdit && role) {
        <span>Role Permissions · <code>{{ role.code }}</code></span>
      } @else {
        <span>Create Role &amp; Configure Permissions</span>
      }
    </h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content class="dialog-body">
      <form [formGroup]="form" class="meta-grid" (ngSubmit)="save()">
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>Role Code</mat-label>
          <input matInput formControlName="code" placeholder="e.g. SeniorWarehouse" />
          @if (form.controls.code.hasError('required')) {
            <mat-error>Role code is required.</mat-error>
          } @else if (form.controls.code.hasError('pattern')) {
            <mat-error>Letters, numbers, and underscores (_) only.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>Display Name</mat-label>
          <input matInput formControlName="name" placeholder="e.g. Senior Warehouse Staff" />
          @if (form.controls.name.hasError('required')) {
            <mat-error>Role name is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline" subscriptSizing="dynamic" class="meta-grid__desc">
          <mat-label>Responsibilities &amp; Data Scope Description</mat-label>
          <input matInput formControlName="description" placeholder="Describe the permissions and scope of this role..." />
        </mat-form-field>

        <div class="meta-grid__toggle">
          <mat-slide-toggle formControlName="isActive" [disabled]="isSystemAdmin">
            Active
          </mat-slide-toggle>
        </div>
      </form>

      <div class="matrix-toolbar">
        <div class="matrix-summary">
          <strong>Menu &amp; Action Permission Matrix</strong>
          <span class="badge">{{ selectedCount() }} / {{ totalPermissions }} permissions enabled</span>
          @if (isSystemAdmin) {
            <span class="admin-note">The Admin role has full system permissions by default</span>
          }
        </div>

        @if (!isSystemAdmin) {
          <div class="quick-actions">
            <button mat-stroked-button type="button" (click)="selectAll()">
              <mat-icon>done_all</mat-icon> Select All
            </button>
            <button mat-stroked-button type="button" (click)="selectReadOnly()">
              <mat-icon>visibility</mat-icon> Read-Only
            </button>
            <button mat-stroked-button type="button" (click)="clearAll()">
              <mat-icon>clear_all</mat-icon> Clear All
            </button>
          </div>
        }
      </div>

      <div class="matrix-scroll">
        <table class="matrix-table">
          <thead>
            <tr>
              <th class="col-menu">Menu / Feature</th>
              <th class="col-chk">Show Menu</th>
              <th class="col-chk">View</th>
              <th class="col-chk">Create</th>
              <th class="col-chk">Edit</th>
              <th class="col-chk">Delete</th>
              <th class="col-chk">Import</th>
              <th class="col-chk">Export</th>
              <th class="col-special">Approval / Special Actions</th>
              <th class="col-chk">All Row</th>
            </tr>
          </thead>
          <tbody>
            @for (group of matrixGroups; track group.groupName) {
              <tr class="group-row">
                <td colspan="10">
                  <span class="group-title">{{ group.groupName }}</span>
                </td>
              </tr>
              @for (row of group.rows; track row.menuKey) {
                <tr>
                  <td class="col-menu">
                    <strong>{{ row.menuLabel }}</strong>
                  </td>
                  <td class="col-chk">
                    @if (row.menu; as p) {
                      <mat-checkbox
                        [checked]="isChecked(p.code)"
                        [disabled]="isSystemAdmin"
                        (change)="toggle(p, $event.checked, row)"
                        [matTooltip]="p.name"
                      />
                    } @else { <span class="dash">—</span> }
                  </td>
                  <td class="col-chk">
                    @if (row.view; as p) {
                      <mat-checkbox
                        [checked]="isChecked(p.code)"
                        [disabled]="isSystemAdmin"
                        (change)="toggle(p, $event.checked, row)"
                        [matTooltip]="p.name"
                      />
                    } @else { <span class="dash">—</span> }
                  </td>
                  <td class="col-chk">
                    @if (row.create; as p) {
                      <mat-checkbox
                        [checked]="isChecked(p.code)"
                        [disabled]="isSystemAdmin"
                        (change)="toggle(p, $event.checked, row)"
                        [matTooltip]="p.name"
                      />
                    } @else { <span class="dash">—</span> }
                  </td>
                  <td class="col-chk">
                    @if (row.update; as p) {
                      <mat-checkbox
                        [checked]="isChecked(p.code)"
                        [disabled]="isSystemAdmin"
                        (change)="toggle(p, $event.checked, row)"
                        [matTooltip]="p.name"
                      />
                    } @else { <span class="dash">—</span> }
                  </td>
                  <td class="col-chk">
                    @if (row.delete; as p) {
                      <mat-checkbox
                        [checked]="isChecked(p.code)"
                        [disabled]="isSystemAdmin"
                        (change)="toggle(p, $event.checked, row)"
                        [matTooltip]="p.name"
                      />
                    } @else { <span class="dash">—</span> }
                  </td>
                  <td class="col-chk">
                    @if (row.importPerm; as p) {
                      <mat-checkbox
                        [checked]="isChecked(p.code)"
                        [disabled]="isSystemAdmin"
                        (change)="toggle(p, $event.checked, row)"
                        [matTooltip]="p.name"
                      />
                    } @else { <span class="dash">—</span> }
                  </td>
                  <td class="col-chk">
                    @if (row.exportPerm; as p) {
                      <mat-checkbox
                        [checked]="isChecked(p.code)"
                        [disabled]="isSystemAdmin"
                        (change)="toggle(p, $event.checked, row)"
                        [matTooltip]="p.name"
                      />
                    } @else { <span class="dash">—</span> }
                  </td>
                  <td class="col-special">
                    @if (row.specials.length > 0) {
                      <div class="special-list">
                        @for (p of row.specials; track p.code) {
                          <mat-checkbox
                            [checked]="isChecked(p.code)"
                            [disabled]="isSystemAdmin"
                            (change)="toggle(p, $event.checked, row)"
                            [matTooltip]="p.code"
                          >
                            <span class="special-label">{{ p.name }}</span>
                          </mat-checkbox>
                        }
                      </div>
                    } @else {
                      <span class="dash">—</span>
                    }
                  </td>
                  <td class="col-chk">
                    <mat-checkbox
                      [checked]="isRowAllChecked(row)"
                      [indeterminate]="isRowIndeterminate(row)"
                      [disabled]="isSystemAdmin"
                      (change)="toggleRow(row, $event.checked)"
                      matTooltip="Toggle all permissions in this row"
                    />
                  </td>
                </tr>
              }
            }
          </tbody>
        </table>
      </div>

      @if (errorMessage(); as message) {
        <div class="dialog-error">
          <mat-icon>error_outline</mat-icon>
          <span>{{ message }}</span>
        </div>
      }
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()" [disabled]="saving()">Close</button>
      <button mat-flat-button color="primary" type="button" (click)="save()" [disabled]="saving()">
        <mat-icon>save</mat-icon>
        {{ isEdit ? 'Save Permissions' : 'Create Role' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .dialog-head {
      display: flex;
      align-items: center;
      gap: 10px;
      margin: 0;
      code {
        background: #eef2ff;
        color: #1d4ed8;
        padding: 2px 8px;
        border-radius: 6px;
        font-size: 15px;
      }
    }
    .dialog-body {
      width: min(1080px, 92vw);
      max-height: 76vh;
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding-top: 8px !important;
    }
    .meta-grid {
      display: grid;
      grid-template-columns: 180px 220px 1fr auto;
      gap: 10px;
      align-items: center;
    }
    .meta-grid__toggle {
      padding: 0 4px;
    }
    .matrix-toolbar {
      display: flex;
      justify-content: space-between;
      align-items: center;
      flex-wrap: wrap;
      gap: 8px;
      padding: 8px 12px;
      border-radius: 10px;
      background: #f8fafc;
      border: 1px solid #e2e8f0;
    }
    .matrix-summary {
      display: flex;
      align-items: center;
      gap: 10px;
      flex-wrap: wrap;
    }
    .badge {
      font-size: 12px;
      font-weight: 600;
      padding: 2px 10px;
      border-radius: 999px;
      background: #dbeafe;
      color: #1d4ed8;
    }
    .admin-note {
      font-size: 12px;
      color: #b45309;
      background: #fef3c7;
      padding: 2px 10px;
      border-radius: 999px;
    }
    .quick-actions {
      display: flex;
      gap: 6px;
      flex-wrap: wrap;
    }
    .matrix-scroll {
      overflow: auto;
      max-height: 46vh;
      border: 1px solid #e2e8f0;
      border-radius: 10px;
    }
    .matrix-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 13px;
    }
    .matrix-table thead th {
      position: sticky;
      top: 0;
      z-index: 2;
      background: #f1f5f9;
      color: #334155;
      font-weight: 600;
      padding: 8px 6px;
      border-bottom: 1px solid #cbd5e1;
      text-align: center;
      white-space: nowrap;
    }
    .matrix-table thead th.col-menu,
    .matrix-table thead th.col-special {
      text-align: left;
      padding-left: 12px;
    }
    .matrix-table tbody td {
      padding: 4px 6px;
      border-bottom: 1px solid #f1f5f9;
      vertical-align: middle;
    }
    .col-menu {
      min-width: 175px;
      padding-left: 12px !important;
      color: #0f172a;
    }
    .col-chk {
      text-align: center;
      width: 64px;
    }
    .col-special {
      min-width: 220px;
      padding-left: 10px !important;
    }
    .group-row td {
      background: #eff6ff;
      padding: 6px 12px !important;
      border-top: 1px solid #dbeafe;
      border-bottom: 1px solid #dbeafe;
    }
    .group-title {
      font-size: 11.5px;
      font-weight: 700;
      letter-spacing: 0.05em;
      text-transform: uppercase;
      color: #1e40af;
    }
    .special-list {
      display: flex;
      flex-wrap: wrap;
      gap: 2px 10px;
    }
    .special-label {
      font-size: 12px;
      color: #334155;
    }
    .dash {
      color: #cbd5e1;
    }
    .dialog-error {
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 10px 14px;
      border-radius: 8px;
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
      font-size: 13.5px;
    }
    @media (max-width: 820px) {
      .meta-grid {
        grid-template-columns: 1fr;
      }
    }
  `,
})
export class RoleFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly users = inject(UsersService);
  private readonly lookups = inject(LookupsService);
  private readonly auth = inject(AuthService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<RoleFormDialog, boolean>);
  private readonly data = inject<RoleFormDialogData>(MAT_DIALOG_DATA);

  readonly role = this.data.role;
  readonly isEdit = this.role !== null;
  readonly isSystemAdmin = this.role?.code === RoleCodes.Admin;
  readonly totalPermissions = this.data.allPermissions.length;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  private readonly selectedSet = signal<Set<string>>(
    new Set(
      this.isSystemAdmin
        ? this.data.allPermissions.map((p) => p.code)
        : (this.role?.policies ?? []),
    ),
  );

  readonly selectedCount = computed(() => this.selectedSet().size);
  readonly matrixGroups: MatrixGroup[] = this.buildMatrix(this.data.allPermissions);

  readonly form = this.fb.nonNullable.group({
    code: [
      { value: this.role?.code ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(64), Validators.pattern(/^[A-Za-z0-9_]+$/)],
    ],
    name: [this.role?.name ?? '', [Validators.required, Validators.maxLength(128)]],
    description: [this.role?.description ?? '', [Validators.maxLength(256)]],
    isActive: [this.role?.isActive ?? true],
  });

  isChecked(code: string): boolean {
    return this.selectedSet().has(code);
  }

  toggle(perm: PermissionItem, checked: boolean, row: MatrixRow): void {
    const next = new Set(this.selectedSet());
    if (checked) {
      next.add(perm.code);
      // Bật một nút thao tác (Create/Update/Import/Approve...) tự động bật Menu & View tương ứng cho tiện dùng.
      if (perm.actionType !== 'Menu') {
        if (row.menu) next.add(row.menu.code);
        if (row.view && perm.actionType !== 'View') next.add(row.view.code);
      }
    } else {
      next.delete(perm.code);
      // Tắt Menu thì tắt luôn các quyền con của dòng đó để tránh lệch.
      if (perm.actionType === 'Menu') {
        row.allCodes.forEach((c) => next.delete(c));
      }
    }
    this.selectedSet.set(next);
  }

  isRowAllChecked(row: MatrixRow): boolean {
    const set = this.selectedSet();
    return row.allCodes.length > 0 && row.allCodes.every((c) => set.has(c));
  }

  isRowIndeterminate(row: MatrixRow): boolean {
    const set = this.selectedSet();
    const hit = row.allCodes.filter((c) => set.has(c)).length;
    return hit > 0 && hit < row.allCodes.length;
  }

  toggleRow(row: MatrixRow, checked: boolean): void {
    const next = new Set(this.selectedSet());
    row.allCodes.forEach((c) => (checked ? next.add(c) : next.delete(c)));
    this.selectedSet.set(next);
  }

  selectAll(): void {
    this.selectedSet.set(new Set(this.data.allPermissions.map((p) => p.code)));
  }

  selectReadOnly(): void {
    const readOnly = this.data.allPermissions
      .filter((p) => p.actionType === 'Menu' || p.actionType === 'View' || p.actionType === 'Export')
      .map((p) => p.code);
    this.selectedSet.set(new Set(readOnly));
  }

  clearAll(): void {
    this.selectedSet.set(new Set());
  }

  save(): void {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);

    const v = this.form.getRawValue();
    const permissionCodes = Array.from(this.selectedSet());

    const req$ =
      this.isEdit && this.role
        ? this.users.updateRole(this.role.id, {
            name: v.name.trim(),
            description: v.description.trim() || null,
            isActive: this.isSystemAdmin ? true : v.isActive,
            permissionCodes: this.isSystemAdmin ? undefined : permissionCodes,
          })
        : this.users.createRole({
            code: v.code.trim(),
            name: v.name.trim(),
            description: v.description.trim() || null,
            isActive: v.isActive,
            permissionCodes,
          });

    req$.subscribe({
      next: (saved) => {
        this.lookups.refreshRoles();
        this.auth.refreshMe();
        this.notifications.success(
          this.isEdit
            ? `Saved permissions for role ${saved.code} (${saved.policies.length} permissions).`
            : `Created role ${saved.code} (${saved.policies.length} permissions).`,
        );
        this.dialogRef.close(true);
      },
      error: (err: unknown) => {
        this.saving.set(false);
        this.errorMessage.set(toApiError(err).message);
      },
    });
  }

  cancel(): void {
    this.dialogRef.close(false);
  }

  private buildMatrix(perms: PermissionItem[]): MatrixGroup[] {
    const groupOrder = ['Dashboard', 'Outbound', 'Inbound', 'Warehouse', 'Purchasing', 'Master', 'System'];
    const rowMap = new Map<string, MatrixRow>();

    for (const p of perms) {
      const key = `${p.moduleGroup}::${p.menuKey}`;
      let row = rowMap.get(key);
      if (!row) {
        row = {
          moduleGroup: p.moduleGroup,
          menuKey: p.menuKey,
          menuLabel: p.menuLabel,
          sortOrder: p.sortOrder,
          specials: [],
          allCodes: [],
        };
        rowMap.set(key, row);
      }

      row.allCodes.push(p.code);
      switch (p.actionType) {
        case 'Menu':
          row.menu = p;
          break;
        case 'View':
          row.view = p;
          break;
        case 'Create':
          row.create = p;
          break;
        case 'Update':
          row.update = p;
          break;
        case 'Delete':
          row.delete = p;
          break;
        case 'Import':
          row.importPerm = p;
          break;
        case 'Export':
          row.exportPerm = p;
          break;
        default:
          row.specials.push(p);
          break;
      }
    }

    const byGroup = new Map<string, MatrixRow[]>();
    for (const row of rowMap.values()) {
      const list = byGroup.get(row.moduleGroup) ?? [];
      list.push(row);
      byGroup.set(row.moduleGroup, list);
    }

    return Array.from(byGroup.entries())
      .sort(([a], [b]) => {
        const ia = groupOrder.indexOf(a);
        const ib = groupOrder.indexOf(b);
        return (ia === -1 ? 99 : ia) - (ib === -1 ? 99 : ib);
      })
      .map(([groupName, rows]) => ({
        groupName,
        rows: rows.sort((a, b) => a.sortOrder - b.sortOrder),
      }));
  }
}
