import { Component, computed, input, output, signal } from '@angular/core';

/**
 * Bàn phím ảo cho ô "Actual" trên tablet.
 *
 * Bàn phím hệ điều hành trên tablet che mất nửa bảng và có cả chữ lẫn dấu —
 * thứ không ai cần khi nhập số lượng. Đây là mười chữ số, một dấu chấm và một
 * nút xóa, neo ở góc phải dưới để ngón tay không che dòng đang nhập.
 *
 * Giới hạn được kiểm ngay tại đây: gõ quá số kế hoạch hoặc quá tồn thì nút OK
 * tắt và lý do hiện ngay dưới con số, chứ không để người dùng bấm xong mới ăn
 * một thông báo lỗi từ máy chủ.
 */
@Component({
  selector: 'app-tablet-keypad',
  template: `
    <button type="button" class="tb__pad-mask" aria-label="Close keypad" (click)="dismissed.emit()"></button>

    <div class="tb__pad" role="dialog" [attr.aria-label]="'Enter actual quantity for ' + part()">
      <div class="tb__pad-part">{{ part() }}</div>
      <div class="tb__pad-name">{{ name() }}</div>

      <div class="tb__pad-value" [class.tb__pad-value--bad]="tooMuch()">
        <span>Actual</span>
        <span class="tb__pad-number" [class.tb__pad-number--bad]="tooMuch()">
          {{ shown() }}<span class="tb__pad-unit"> {{ unit() }}</span>
        </span>
      </div>

      <div class="tb__pad-note" [class.tb__pad-note--bad]="tooMuch()">{{ note() }}</div>

      <div class="tb__keys">
        @for (key of keys; track key) {
          <button
            type="button"
            class="tb__key"
            [class.tb__key--wipe]="key === 'C'"
            [attr.aria-label]="key === 'C' ? 'Clear' : key"
            (click)="press(key)"
          >
            {{ key }}
          </button>
        }
      </div>

      <div class="tb__pad-actions">
        <button type="button" class="tb__pad-btn" (click)="dismissed.emit()">Cancel</button>
        <button
          type="button"
          class="tb__pad-btn tb__pad-btn--ok"
          [disabled]="tooMuch()"
          (click)="confirm()"
        >
          OK
        </button>
      </div>
    </div>
  `,
  // Dùng chung bảng kiểu với màn tablet: bàn phím là một phần của màn đó.
  styleUrl: './tablet-board.scss',
})
export class TabletKeypad {
  readonly part = input.required<string>();
  readonly name = input<string>('');
  readonly unit = input<string>('');

  /** Số đang có của dòng, hiện sẵn để sửa. */
  readonly value = input<number>(0);

  /** Trần cho phép: nhỏ hơn giữa số kế hoạch và tồn khả dụng. */
  readonly max = input<number>(0);

  /** Câu giải thích trần, ví dụ "Plan 100 · stock 60". */
  readonly limitLabel = input<string>('');

  readonly accepted = output<number>();
  readonly dismissed = output<void>();

  protected readonly keys = ['7', '8', '9', '4', '5', '6', '1', '2', '3', '.', '0', 'C'];

  /** Rỗng = chưa gõ gì, vẫn đang hiện số cũ. */
  private readonly typed = signal<string | null>(null);

  protected readonly shown = computed(() => {
    const typed = this.typed();

    return typed === null ? String(this.value()) : typed === '' ? '0' : typed;
  });

  protected readonly entered = computed(() => {
    const value = Number(this.shown());

    return Number.isFinite(value) ? value : 0;
  });

  protected readonly tooMuch = computed(() => this.entered() > this.max());

  protected readonly note = computed(() =>
    this.tooMuch() ? `Cannot go above ${this.max()}` : this.limitLabel(),
  );

  protected press(key: string): void {
    if (key === 'C') {
      this.typed.set('');
      return;
    }

    const current = this.typed() ?? '';

    if (key === '.' && current.includes('.')) {
      return;
    }

    // Gõ chữ số đầu tiên là thay con số cũ, không phải nối vào đuôi nó.
    const next = current === '0' && key !== '.' ? key : current + key;

    this.typed.set(next.length > 9 ? current : next);
  }

  protected confirm(): void {
    if (!this.tooMuch()) {
      this.accepted.emit(this.entered());
    }
  }
}
