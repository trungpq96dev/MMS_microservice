import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { ShortageReason, ShortageReasonScope } from '../../core/models/master-data.models';
import { ShortageReasonLookupService } from '../../core/services/shortage-reason-lookup.service';

/**
 * Ô chọn lý do thiếu hàng dùng chung cho màn Picking (Issuing) và Receiving.
 *
 * Danh sách lấy từ master Shortage Reasons, lọc sẵn theo phạm vi và chỉ gồm lý
 * do đang bật — Admin thêm lý do mới ở màn Master là nó hiện ra đây, không phải
 * sửa code. Dòng đã lấy/nhận đủ thì ô bị khoá vì không có gì để giải thích.
 */
@Component({
  selector: 'app-shortage-reason-select',
  imports: [MatIconModule],
  template: `
    <div class="srs" [class.srs--set]="!!value()" [class.srs--off]="disabled()">
      <!-- Chọn bằng [selected] trên từng option: danh sách lý do về sau khi
           màn đã dựng, nên gán [value] cho <select> lúc chưa có option nào thì
           ô rơi về chỗ trống dù dòng đã có lý do. -->
      <select
        class="srs__input"
        [disabled]="disabled() || loading()"
        (change)="pick($event)"
        [attr.aria-label]="label()"
      >
        <option value="" [selected]="value() == null">{{ placeholder() }}</option>
        @for (reason of options(); track reason.id) {
          <option [value]="reason.id" [selected]="reason.id === value()">{{ reason.nameEn }}</option>
        }
      </select>
      @if (value()) {
        <mat-icon class="srs__mark">check_circle</mat-icon>
      }
    </div>
  `,
  styles: `
    .srs {
      position: relative;
      display: flex;
      align-items: center;
      gap: 6px;
      min-width: 0;
    }
    .srs__input {
      flex: 1;
      min-width: 0;
      height: 40px;
      padding: 0 8px;
      border-radius: 8px;
      border: 1.5px solid var(--mat-sys-outline);
      background: var(--mat-sys-surface);
      color: var(--mat-sys-on-surface);
      font: inherit;
      font-size: 13px;
    }
    .srs--set .srs__input {
      border-color: #15803d;
      background: #e7f6ec;
      color: #14532d;
      font-weight: 600;
    }
    .srs--off .srs__input {
      opacity: 0.5;
    }
    .srs__mark {
      color: #15803d;
      font-size: 20px;
      width: 20px;
      height: 20px;
      flex-shrink: 0;
    }
  `,
})
export class ShortageReasonSelectComponent implements OnInit {
  private readonly lookup = inject(ShortageReasonLookupService);

  /** Picking cho màn lấy hàng, Receiving cho màn nhận hàng. */
  readonly scope = input.required<ShortageReasonScope>();
  readonly value = input<number | null>(null);
  readonly disabled = input(false);
  readonly label = input('Shortage reason');
  readonly changed = output<number | null>();

  protected readonly loading = signal(true);
  private readonly all = signal<ShortageReason[]>([]);

  protected readonly options = computed(() => this.all());

  protected readonly placeholder = computed(() =>
    this.disabled() ? '—' : this.loading() ? 'Loading…' : 'Choose reason',
  );

  // Đọc input bắt buộc trong ngOnInit chứ không phải constructor: lúc dựng
  // component Angular chưa gán giá trị cho input.required.
  ngOnInit(): void {
    this.lookup.forScope(this.scope()).subscribe({
      next: (list) => {
        this.all.set(list);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }

  protected pick(event: Event): void {
    const raw = (event.target as HTMLSelectElement).value;
    this.changed.emit(raw === '' ? null : Number(raw));
  }
}
