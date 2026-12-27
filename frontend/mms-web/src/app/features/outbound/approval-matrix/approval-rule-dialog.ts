import { COMMA, ENTER, SEMICOLON } from '@angular/cdk/keycodes';
import { Component, computed, inject, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatChipInputEvent, MatChipsModule } from '@angular/material/chips';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatStepper, MatStepperModule } from '@angular/material/stepper';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Department, UserAdmin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import {
  IssueApprovalRule,
  IssueApprovalRulesService,
} from '../../../core/services/issue-approval-rules.service';
import { NotificationService } from '../../../core/services/notification.service';

export interface ApprovalRuleDialogData {
  rule: IssueApprovalRule | null;
  users: UserAdmin[];
  departments: Department[];
}

/** Ba kiểu phạm vi, đúng theo thứ tự ưu tiên khi hệ thống dò quy tắc. */
type ScopeKind = 'user' | 'title' | 'dept';

interface ScopeOption {
  kind: ScopeKind;
  icon: string;
  title: string;
  hint: string;
  priority: number;
}

const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/**
 * Ô phạm vi phải khớp với kiểu đang chọn. Gom vào một validator của cả nhóm
 * thay vì bật/tắt validator từng ô — đỡ quên khi người dùng đổi qua đổi lại.
 */
function scopeValidator(group: AbstractControl) {
  const kind = group.get('scopeKind')?.value as ScopeKind;
  const userId = group.get('requesterUserId')?.value as number | null;
  const deptId = group.get('departmentId')?.value as number | null;
  const jobTitle = ((group.get('requesterJobTitle')?.value as string) ?? '').trim();

  if (kind === 'user') {
    return userId ? null : { requesterRequired: true };
  }
  if (kind === 'title') {
    if (!deptId) return { departmentRequired: true };
    return jobTitle ? null : { jobTitleRequired: true };
  }
  return deptId ? null : { departmentRequired: true };
}

@Component({
  selector: 'app-approval-rule-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatStepperModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatSlideToggleModule,
    MatChipsModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressBarModule,
  ],
  template: `
    <h2 mat-dialog-title class="dlg-title">
      <mat-icon color="primary">rule_folder</mat-icon>
      <span>{{ isEdit ? 'Update approval rule' : 'New approval rule' }}</span>
    </h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content class="dlg-body">
      <mat-stepper #stepper [linear]="!isEdit" (selectionChange)="stepIndex.set($event.selectedIndex)">
        <!-- ------------------------------------------------ 1. Phạm vi -->
        <mat-step [stepControl]="scopeForm" label="Who it applies to">
          <div class="step" [formGroup]="scopeForm">
            <p class="step__lead">Who does this rule apply to when they raise an issue request?</p>

            <div class="scope-cards">
              @for (opt of scopeOptions; track opt.kind) {
                <button
                  type="button"
                  class="scope-card"
                  [class.scope-card--on]="scopeKind() === opt.kind"
                  (click)="pickScope(opt.kind)"
                >
                  <mat-icon>{{ opt.icon }}</mat-icon>
                  <strong>{{ opt.title }}</strong>
                  <span class="scope-card__hint">{{ opt.hint }}</span>
                  <span class="scope-card__prio">Priority #{{ opt.priority }}</span>
                </button>
              }
            </div>

            <div class="row">
              @if (scopeKind() === 'user') {
                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                  <mat-label>Requester</mat-label>
                  <mat-select formControlName="requesterUserId" (selectionChange)="onRequesterChanged($event.value)">
                    @for (u of activeUsers; track u.id) {
                      <mat-option [value]="u.id">
                        {{ u.fullName }} ({{ u.userName }}) — {{ u.departmentName || 'N/A' }}
                      </mat-option>
                    }
                  </mat-select>
                </mat-form-field>
              } @else {
                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                  <mat-label>Department</mat-label>
                  <mat-select formControlName="departmentId">
                    @for (d of departments; track d.id) {
                      <mat-option [value]="d.id">{{ d.code }} · {{ d.name }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>

                @if (scopeKind() === 'title') {
                  <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                    <mat-label>Job title</mat-label>
                    <input matInput formControlName="requesterJobTitle" placeholder="e.g. Maintenance Engineer" />
                  </mat-form-field>
                }
              }

              @if (showPriority()) {
                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="narrow">
                  <mat-label>Priority</mat-label>
                  <input matInput type="number" formControlName="priority" min="1" />
                </mat-form-field>
              }
            </div>

            <div class="preview">
              <mat-icon>alt_route</mat-icon>
              <span [innerHTML]="scopeSentence()"></span>
              @if (!showPriority()) {
                <button type="button" class="link" (click)="showPriority.set(true)">Change priority</button>
              }
            </div>
          </div>
        </mat-step>

        <!-- --------------------------------------------- 2. Người duyệt -->
        <mat-step [stepControl]="approverForm" label="Approvers">
          <div class="step" [formGroup]="approverForm">
            <div class="block">
              <div class="block__head">
                <mat-icon>verified_user</mat-icon>
                <span>Level 1 approver</span>
                <em>required</em>
              </div>
              <div class="row">
                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                  <mat-label>Approver</mat-label>
                  <mat-select formControlName="leaderApproverUserId" (selectionChange)="onLeaderChanged($event.value)">
                    @for (u of activeUsers; track u.id) {
                      <mat-option [value]="u.id">
                        {{ u.fullName }} ({{ u.userName }}){{ u.jobTitle ? ' · ' + u.jobTitle : '' }}
                      </mat-option>
                    }
                  </mat-select>
                </mat-form-field>

                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                  <mat-label>Email</mat-label>
                  <input matInput type="email" formControlName="leaderEmail" [readonly]="contactLocked()" />
                </mat-form-field>

                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                  <mat-label>Phone</mat-label>
                  <input matInput formControlName="leaderPhone" [readonly]="contactLocked()" />
                </mat-form-field>
              </div>
              <p class="block__note">
                Taken from the user profile.
                @if (contactLocked()) {
                  <button type="button" class="link" (click)="contactLocked.set(false)">Override contacts</button>
                } @else {
                  <strong>Overriding — these values are used instead of the profile.</strong>
                }
              </p>
            </div>

            <div class="block">
              @if (showBackup()) {
                <div class="block__head">
                  <mat-icon>supervisor_account</mat-icon>
                  <span>Backup approver</span>
                  <button type="button" class="link" (click)="clearBackup()">Remove</button>
                </div>
                <div class="row">
                  <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                    <mat-label>Backup approver</mat-label>
                    <mat-select formControlName="backupLeaderUserId" (selectionChange)="onBackupChanged($event.value)">
                      <mat-option [value]="null">— None —</mat-option>
                      @for (u of activeUsers; track u.id) {
                        <mat-option [value]="u.id">{{ u.fullName }} ({{ u.userName }})</mat-option>
                      }
                    </mat-select>
                  </mat-form-field>
                  <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                    <mat-label>Backup email</mat-label>
                    <input matInput type="email" formControlName="backupLeaderEmail" />
                  </mat-form-field>
                  <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                    <mat-label>Backup phone</mat-label>
                    <input matInput formControlName="backupLeaderPhone" />
                  </mat-form-field>
                </div>
              } @else {
                <button mat-stroked-button type="button" (click)="showBackup.set(true)">
                  <mat-icon>add</mat-icon>
                  Add a backup approver (optional)
                </button>
              }
            </div>

            <div class="block">
              <div class="block__head">
                <mat-icon>warehouse</mat-icon>
                <span>Level 2 GPS reviewer</span>
                <em>optional</em>
              </div>
              <div class="row">
                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                  <mat-label>GPS reviewer</mat-label>
                  <mat-select formControlName="gpsApproverUserId" (selectionChange)="onGpsChanged($event.value)">
                    <mat-option [value]="null">— Send to the whole GPS group —</mat-option>
                    @for (u of activeUsers; track u.id) {
                      <mat-option [value]="u.id">{{ u.fullName }} ({{ u.userName }})</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
                @if (approver().gpsApproverUserId) {
                  <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                    <mat-label>GPS email</mat-label>
                    <input matInput type="email" formControlName="gpsEmail" />
                  </mat-form-field>
                  <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                    <mat-label>GPS phone</mat-label>
                    <input matInput formControlName="gpsPhone" />
                  </mat-form-field>
                }
              </div>
            </div>

            <mat-form-field appearance="outline" subscriptSizing="dynamic" class="full">
              <mat-label>CC emails</mat-label>
              <mat-chip-grid #ccGrid>
                @for (email of ccList(); track email) {
                  <mat-chip-row (removed)="removeCc(email)">
                    {{ email }}
                    <button matChipRemove type="button" aria-label="Remove"><mat-icon>cancel</mat-icon></button>
                  </mat-chip-row>
                }
              </mat-chip-grid>
              <input
                placeholder="Type an email, press Enter"
                [matChipInputFor]="ccGrid"
                [matChipInputSeparatorKeyCodes]="separatorKeys"
                (matChipInputTokenEnd)="addCc($event)"
              />
            </mat-form-field>
          </div>
        </mat-step>

        <!-- ------------------------------------------------ 3. Xác nhận -->
        <mat-step [stepControl]="finishForm" label="Review">
          <div class="step" [formGroup]="finishForm">
            <div class="chain">
              <span class="chain__node chain__node--req">{{ scopeTargetLabel() }}</span>
              <mat-icon>arrow_right_alt</mat-icon>
              <span class="chain__node">L1 · {{ userLabel(approver().leaderApproverUserId) }}</span>
              @if (approver().backupLeaderUserId) {
                <mat-icon>arrow_right_alt</mat-icon>
                <span class="chain__node chain__node--alt">Backup · {{ userLabel(approver().backupLeaderUserId) }}</span>
              }
              <mat-icon>arrow_right_alt</mat-icon>
              <span class="chain__node">
                L2 GPS ·
                {{ approver().gpsApproverUserId ? userLabel(approver().gpsApproverUserId) : 'GPS group' }}
              </span>
              @if (ccList().length) {
                <span class="chain__cc">CC {{ ccList().length }}</span>
              }
            </div>

            <div class="row">
              <mat-form-field appearance="outline" subscriptSizing="dynamic" class="grow">
                <mat-label>Rule name</mat-label>
                <input matInput formControlName="ruleName" />
                @if (suggestedName() && finishForm.controls.ruleName.value !== suggestedName()) {
                  <button
                    matSuffix
                    mat-icon-button
                    type="button"
                    matTooltip="Use the suggested name"
                    (click)="useSuggestedName()"
                  >
                    <mat-icon>auto_fix_high</mat-icon>
                  </button>
                }
              </mat-form-field>
              <div class="toggle-wrap">
                <mat-slide-toggle formControlName="isActive">Active</mat-slide-toggle>
              </div>
            </div>

            <mat-form-field appearance="outline" subscriptSizing="dynamic" class="full">
              <mat-label>Note</mat-label>
              <input matInput formControlName="note" placeholder="Why this rule exists…" />
            </mat-form-field>

            @if (warnings().length) {
              <ul class="warn-list">
                @for (w of warnings(); track w) {
                  <li><mat-icon>warning_amber</mat-icon>{{ w }}</li>
                }
              </ul>
            }
          </div>
        </mat-step>
      </mat-stepper>
    </mat-dialog-content>

    <mat-dialog-actions class="dlg-actions">
      <button mat-button type="button" (click)="cancel()" [disabled]="saving()">Cancel</button>
      @if (errorMessage(); as message) {
        <span class="dialog-error">
          <mat-icon>error_outline</mat-icon>
          {{ message }}
        </span>
      }
      <span class="spacer"></span>
      @if (stepIndex() > 0) {
        <button mat-stroked-button type="button" (click)="back()" [disabled]="saving()">
          <mat-icon>arrow_back</mat-icon>
          Back
        </button>
      }
      @if (stepIndex() < 2) {
        <button mat-flat-button color="primary" type="button" (click)="next()">
          Next
          <mat-icon iconPositionEnd>arrow_forward</mat-icon>
        </button>
      } @else {
        <button mat-flat-button color="primary" type="button" (click)="save()" [disabled]="saving()">
          <mat-icon>save</mat-icon>
          {{ isEdit ? 'Save changes' : 'Create rule' }}
        </button>
      }
    </mat-dialog-actions>
  `,
  styles: `
    .dlg-title {
      display: flex;
      align-items: center;
      gap: 10px;
      margin: 0;
    }

    /* Mỗi bước tự vừa khung, không bắt người dùng cuộn qua 17 ô như bản cũ. */
    .dlg-body {
      width: min(900px, 94vw);
      height: min(470px, 58vh);
      padding-top: 4px !important;
      overflow: hidden;
    }

    .step {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding: 4px 2px 8px;
      /* Mỗi bước vừa khung sẵn; chỉ khi người dùng thêm nhiều email CC thì
         phần này mới cuộn, thay vì cả hộp thoại cuộn như bản cũ. */
      max-height: 100%;
      overflow-y: auto;
    }

    .step__lead {
      margin: 0;
      font-size: 13.5px;
      color: #475569;
    }

    .scope-cards {
      display: grid;
      grid-template-columns: repeat(3, minmax(0, 1fr));
      gap: 10px;
    }

    .scope-card {
      display: flex;
      flex-direction: column;
      align-items: flex-start;
      gap: 2px;
      padding: 10px 12px;
      text-align: left;
      border-radius: 10px;
      border: 1px solid #e2e8f0;
      background: #ffffff;
      cursor: pointer;
      transition: border-color 120ms ease, background 120ms ease;

      mat-icon {
        color: #94a3b8;
      }

      strong {
        font-size: 13px;
        color: #0f172a;
      }

      &__hint {
        font-size: 11.5px;
        color: #64748b;
        line-height: 1.3;
      }

      &__prio {
        margin-top: 2px;
        font-size: 11px;
        color: #94a3b8;
      }

      &:hover {
        border-color: #bfdbfe;
      }

      &--on {
        border-color: #2563eb;
        background: #eff6ff;

        mat-icon {
          color: #2563eb;
        }

        .scope-card__prio {
          color: #1d4ed8;
          font-weight: 600;
        }
      }
    }

    .row {
      display: flex;
      gap: 10px;
      align-items: flex-start;
      flex-wrap: wrap;
    }

    .grow {
      flex: 1 1 200px;
      min-width: 180px;
    }

    .narrow {
      flex: 0 0 120px;
    }

    .full {
      width: 100%;
    }

    .preview {
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 9px 12px;
      border-radius: 10px;
      background: #eff6ff;
      border: 1px solid #bfdbfe;
      color: #1e40af;
      font-size: 13px;
    }

    .block {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .block__head {
      display: flex;
      align-items: center;
      gap: 6px;
      font-size: 12.5px;
      font-weight: 700;
      color: #334155;
      border-bottom: 1px solid #e2e8f0;
      padding-bottom: 4px;

      mat-icon {
        font-size: 18px;
        width: 18px;
        height: 18px;
        color: #2563eb;
      }

      em {
        font-style: normal;
        font-weight: 500;
        font-size: 11px;
        color: #94a3b8;
      }
    }

    .block__note {
      margin: 0;
      font-size: 11.5px;
      color: #64748b;

      strong {
        color: #b45309;
      }
    }

    .link {
      border: none;
      background: none;
      padding: 0 0 0 6px;
      font: inherit;
      font-size: 11.5px;
      color: #2563eb;
      text-decoration: underline;
      cursor: pointer;
    }

    .toggle-wrap {
      display: flex;
      align-items: center;
      padding: 12px 6px 0;
    }

    .chain {
      display: flex;
      align-items: center;
      gap: 6px;
      flex-wrap: wrap;
      padding: 10px 12px;
      border-radius: 10px;
      background: #f8fafc;
      border: 1px solid #e2e8f0;

      mat-icon {
        color: #94a3b8;
      }
    }

    .chain__node {
      padding: 3px 10px;
      border-radius: 999px;
      background: #ffffff;
      border: 1px solid #cbd5e1;
      font-size: 12px;
      color: #0f172a;

      &--req {
        background: #dbeafe;
        border-color: #bfdbfe;
        color: #1d4ed8;
        font-weight: 600;
      }

      &--alt {
        border-style: dashed;
      }
    }

    .chain__cc {
      font-size: 11.5px;
      color: #64748b;
    }

    .warn-list {
      margin: 0;
      padding: 0;
      list-style: none;
      display: flex;
      flex-direction: column;
      gap: 4px;

      li {
        display: flex;
        align-items: center;
        gap: 6px;
        font-size: 12.5px;
        color: #b45309;
      }

      mat-icon {
        font-size: 16px;
        width: 16px;
        height: 16px;
      }
    }

    .dialog-error {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      margin-left: 8px;
      padding: 6px 12px;
      border-radius: 8px;
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
      font-size: 12.5px;

      mat-icon {
        font-size: 18px;
        width: 18px;
        height: 18px;
      }
    }

    .dlg-actions {
      display: flex;
      gap: 8px;
      padding: 8px 24px 16px;
    }

    .spacer {
      flex: 1 1 auto;
    }

    @media (max-width: 780px) {
      .scope-cards {
        grid-template-columns: 1fr;
      }
    }
  `,
})
export class ApprovalRuleDialog {
  private readonly fb = inject(FormBuilder);
  private readonly service = inject(IssueApprovalRulesService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<ApprovalRuleDialog, boolean>);
  private readonly data = inject<ApprovalRuleDialogData>(MAT_DIALOG_DATA);

  private readonly stepper = viewChild<MatStepper>('stepper');

  readonly rule = this.data.rule;
  readonly isEdit = this.rule !== null;
  readonly activeUsers = this.data.users.filter((u) => u.isActive);
  readonly departments = this.data.departments;

  readonly separatorKeys = [ENTER, COMMA, SEMICOLON];

  readonly scopeOptions: ScopeOption[] = [
    {
      kind: 'user',
      icon: 'person',
      title: 'One specific person',
      hint: 'Matched first, before any department rule.',
      priority: 10,
    },
    {
      kind: 'title',
      icon: 'badge',
      title: 'Department + job title',
      hint: 'Everyone in the department holding that job title.',
      priority: 50,
    },
    {
      kind: 'dept',
      icon: 'apartment',
      title: 'Whole department',
      hint: 'Fallback when no rule above matches.',
      priority: 100,
    },
  ];

  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly stepIndex = signal(0);
  readonly showPriority = signal(false);
  readonly contactLocked = signal(true);
  readonly showBackup = signal(this.rule?.backupLeaderUserId != null);
  readonly ccList = signal<string[]>(
    (this.rule?.ccEmails ?? '')
      .split(/[;,]/)
      .map((e) => e.trim())
      .filter(Boolean),
  );

  readonly scopeForm = this.fb.nonNullable.group(
    {
      scopeKind: [this.initialScope()],
      requesterUserId: [this.rule?.requesterUserId ?? (null as number | null)],
      departmentId: [this.rule?.departmentId ?? (null as number | null)],
      requesterJobTitle: [this.rule?.requesterJobTitle ?? ''],
      priority: [this.rule?.priority ?? 10, [Validators.required, Validators.min(1)]],
    },
    { validators: scopeValidator },
  );

  readonly approverForm = this.fb.nonNullable.group({
    leaderApproverUserId: [
      this.rule?.leaderApproverUserId ?? (null as number | null),
      [Validators.required],
    ],
    leaderEmail: [this.rule?.leaderEmail ?? '', [Validators.required, Validators.email]],
    leaderPhone: [this.rule?.leaderPhone ?? '', [Validators.required, Validators.maxLength(32)]],
    backupLeaderUserId: [this.rule?.backupLeaderUserId ?? (null as number | null)],
    backupLeaderEmail: [this.rule?.backupLeaderEmail ?? ''],
    backupLeaderPhone: [this.rule?.backupLeaderPhone ?? ''],
    gpsApproverUserId: [this.rule?.gpsApproverUserId ?? (null as number | null)],
    gpsEmail: [this.rule?.gpsEmail ?? ''],
    gpsPhone: [this.rule?.gpsPhone ?? ''],
  });

  readonly finishForm = this.fb.nonNullable.group({
    ruleName: [this.rule?.ruleName ?? '', [Validators.required, Validators.maxLength(150)]],
    note: [this.rule?.note ?? ''],
    isActive: [this.rule?.isActive ?? true],
  });

  /** Đọc giá trị form bằng signal để câu tóm tắt và sơ đồ tự cập nhật. */
  private readonly scopeValue = toSignal(this.scopeForm.valueChanges, {
    initialValue: this.scopeForm.getRawValue(),
  });
  readonly approver = toSignal(this.approverForm.valueChanges, {
    initialValue: this.approverForm.getRawValue(),
  });
  private readonly finishValue = toSignal(this.finishForm.valueChanges, {
    initialValue: this.finishForm.getRawValue(),
  });

  readonly scopeKind = computed(() => (this.scopeValue().scopeKind ?? 'user') as ScopeKind);

  /** Ai sẽ khớp quy tắc này — dùng cho cả câu tóm tắt lẫn sơ đồ bước 3. */
  readonly scopeTargetLabel = computed(() => {
    const v = this.scopeValue();
    if (this.scopeKind() === 'user') {
      return this.userLabel(v.requesterUserId ?? null) || 'a specific person';
    }
    const dept = this.departments.find((d) => d.id === v.departmentId);
    const deptLabel = dept ? `${dept.code}` : 'a department';
    return this.scopeKind() === 'title'
      ? `${deptLabel} · ${(v.requesterJobTitle ?? '').trim() || 'job title'}`
      : `${deptLabel} · all staff`;
  });

  readonly scopeSentence = computed(() => {
    const priority = this.scopeValue().priority ?? 0;
    return `When <strong>${this.escape(this.scopeTargetLabel())}</strong> raises an issue request, this rule applies (priority #${priority}).`;
  });

  readonly suggestedName = computed(() => {
    const leader = this.userLabel(this.approver().leaderApproverUserId ?? null);
    const target = this.scopeTargetLabel();
    return leader ? `${target} → ${leader}` : '';
  });

  readonly warnings = computed(() => {
    const v = this.approver();
    const out: string[] = [];
    if (v.backupLeaderUserId && (!v.backupLeaderEmail || !v.backupLeaderPhone)) {
      out.push('The backup approver has no email or phone — backup notifications will not be sent.');
    }
    if (v.gpsApproverUserId && (!v.gpsEmail || !v.gpsPhone)) {
      out.push('The GPS reviewer has no email or phone — notifications fall back to the GPS group.');
    }
    if (this.finishValue().isActive === false) {
      out.push('This rule is saved as Inactive, so it will not match any request.');
    }
    return out;
  });

  constructor() {
    this.applyScopeValidators(this.scopeForm.controls.scopeKind.value);
  }

  private initialScope(): ScopeKind {
    if (this.rule?.requesterUserId) return 'user';
    if (this.rule?.requesterJobTitle) return 'title';
    return this.rule ? 'dept' : 'user';
  }

  userLabel(userId: number | null | undefined): string {
    const user = this.activeUsers.find((u) => u.id === userId);
    return user ? user.fullName : '';
  }

  /** Đổi kiểu phạm vi thì xoá ô của kiểu cũ, tránh gửi lên dữ liệu thừa. */
  pickScope(kind: ScopeKind): void {
    const option = this.scopeOptions.find((o) => o.kind === kind)!;
    const controls = this.scopeForm.controls;

    controls.scopeKind.setValue(kind);
    if (kind === 'user') {
      controls.requesterJobTitle.setValue('');
    } else {
      controls.requesterUserId.setValue(null);
      if (kind === 'dept') {
        controls.requesterJobTitle.setValue('');
      }
    }
    if (!this.showPriority()) {
      controls.priority.setValue(option.priority);
    }
    this.applyScopeValidators(kind);
  }

  /**
   * Chỉ ô thuộc kiểu đang chọn mới bắt buộc. Đặt validator ngay trên từng ô
   * (không chỉ trên cả nhóm) để ô còn thiếu tự tô đỏ, thay vì bấm Next mà
   * không thấy chuyện gì xảy ra.
   */
  private applyScopeValidators(kind: ScopeKind): void {
    const c = this.scopeForm.controls;
    c.requesterUserId.setValidators(kind === 'user' ? [Validators.required] : []);
    c.departmentId.setValidators(kind === 'user' ? [] : [Validators.required]);
    c.requesterJobTitle.setValidators(kind === 'title' ? [Validators.required] : []);
    c.requesterUserId.updateValueAndValidity({ emitEvent: false });
    c.departmentId.updateValueAndValidity({ emitEvent: false });
    c.requesterJobTitle.updateValueAndValidity({ emitEvent: false });
  }

  onRequesterChanged(userId: number | null): void {
    const user = this.activeUsers.find((u) => u.id === userId);
    // Phòng ban của người đó dùng cho báo cáo; việc dò quy tắc vẫn theo User Id.
    if (user?.departmentId) {
      this.scopeForm.controls.departmentId.setValue(user.departmentId);
    }
  }

  onLeaderChanged(userId: number | null): void {
    const user = this.activeUsers.find((u) => u.id === userId);
    if (user && this.contactLocked()) {
      this.approverForm.patchValue({
        leaderEmail: user.email ?? '',
        leaderPhone: user.phoneNumber ?? '',
      });
    }
  }

  onBackupChanged(userId: number | null): void {
    const user = this.activeUsers.find((u) => u.id === userId);
    this.approverForm.patchValue({
      backupLeaderEmail: user?.email ?? '',
      backupLeaderPhone: user?.phoneNumber ?? '',
    });
  }

  clearBackup(): void {
    this.showBackup.set(false);
    this.approverForm.patchValue({
      backupLeaderUserId: null,
      backupLeaderEmail: '',
      backupLeaderPhone: '',
    });
  }

  onGpsChanged(userId: number | null): void {
    const user = this.activeUsers.find((u) => u.id === userId);
    this.approverForm.patchValue({
      gpsEmail: user?.email ?? '',
      gpsPhone: user?.phoneNumber ?? '',
    });
  }

  addCc(event: MatChipInputEvent): void {
    const value = event.value.trim();
    if (!value) {
      return;
    }
    if (!EMAIL_RE.test(value)) {
      // Báo ở chân hộp thoại, chỗ duy nhất luôn nhìn thấy ở mọi bước.
      this.errorMessage.set(`"${value}" is not a valid email address.`);
      return;
    }
    if (!this.ccList().includes(value)) {
      this.ccList.update((list) => [...list, value]);
    }
    this.errorMessage.set(null);
    event.chipInput.clear();
  }

  removeCc(email: string): void {
    this.ccList.update((list) => list.filter((e) => e !== email));
  }

  useSuggestedName(): void {
    this.finishForm.controls.ruleName.setValue(this.suggestedName());
  }

  next(): void {
    const current = this.stepIndex() === 0 ? this.scopeForm : this.approverForm;
    if (current.invalid) {
      current.markAllAsTouched();
      this.errorMessage.set(this.firstError());
      return;
    }
    this.errorMessage.set(null);

    // Sang bước cuối mà chưa có tên thì điền sẵn tên gợi ý, khỏi phải nghĩ.
    if (this.stepIndex() === 1 && !this.finishForm.controls.ruleName.value.trim()) {
      this.useSuggestedName();
    }
    this.stepper()?.next();
  }

  back(): void {
    this.errorMessage.set(null);
    this.stepper()?.previous();
  }

  private firstError(): string {
    if (this.scopeForm.hasError('requesterRequired')) return 'Select the requester this rule applies to.';
    if (this.scopeForm.hasError('departmentRequired')) return 'Select a department.';
    if (this.scopeForm.hasError('jobTitleRequired')) return 'Enter the job title this rule applies to.';
    if (this.approverForm.controls.leaderApproverUserId.invalid) return 'Select the Level 1 approver.';
    if (this.approverForm.controls.leaderEmail.invalid) return 'The Level 1 approver needs a valid email.';
    if (this.approverForm.controls.leaderPhone.invalid) return 'The Level 1 approver needs a phone number.';
    return 'Please complete the highlighted fields.';
  }

  save(): void {
    if (this.saving()) {
      return;
    }
    if (this.scopeForm.invalid || this.approverForm.invalid || this.finishForm.invalid) {
      this.scopeForm.markAllAsTouched();
      this.approverForm.markAllAsTouched();
      this.finishForm.markAllAsTouched();
      this.errorMessage.set(
        this.finishForm.controls.ruleName.invalid ? 'Enter a rule name.' : this.firstError(),
      );
      return;
    }

    const scope = this.scopeForm.getRawValue();
    const approver = this.approverForm.getRawValue();
    const finish = this.finishForm.getRawValue();
    const kind = scope.scopeKind as ScopeKind;

    this.saving.set(true);
    this.errorMessage.set(null);

    const payload = {
      ruleName: finish.ruleName.trim(),
      departmentId: scope.departmentId,
      requesterUserId: kind === 'user' ? scope.requesterUserId : null,
      requesterJobTitle: kind === 'title' ? scope.requesterJobTitle.trim() : null,
      leaderApproverUserId: approver.leaderApproverUserId!,
      leaderEmail: approver.leaderEmail.trim() || null,
      leaderPhone: approver.leaderPhone.trim() || null,
      backupLeaderUserId: this.showBackup() ? approver.backupLeaderUserId : null,
      backupLeaderEmail: this.showBackup() ? approver.backupLeaderEmail.trim() || null : null,
      backupLeaderPhone: this.showBackup() ? approver.backupLeaderPhone.trim() || null : null,
      gpsApproverUserId: approver.gpsApproverUserId,
      gpsEmail: approver.gpsEmail.trim() || null,
      gpsPhone: approver.gpsPhone.trim() || null,
      ccEmails: this.ccList().join('; ') || null,
      priority: Number(scope.priority) || 100,
      isActive: finish.isActive,
      note: finish.note.trim() || null,
    };

    const req$ =
      this.isEdit && this.rule
        ? this.service.update(this.rule.id, payload)
        : this.service.create(payload);

    req$.subscribe({
      next: () => {
        this.notifications.success(
          this.isEdit ? 'Approval rule updated.' : 'Approval rule created.',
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

  private escape(text: string): string {
    return text.replace(/[&<>"]/g, (c) => `&#${c.charCodeAt(0)};`);
  }
}
