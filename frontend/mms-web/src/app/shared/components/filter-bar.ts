import { Component, EventEmitter, Input, Output } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';

/**
 * Thanh lọc dùng chung cho mọi màn hình danh sách.
 *
 * Các ô nhập (fb-search, fb-select, fb-dates, fb-toggle) chỉ ghi vào signal của
 * trang; API chỉ được gọi khi người dùng bấm Search hoặc nhấn Enter trong ô
 * nhập. Với dữ liệu lớn thì mỗi lần gõ phím không được phép tốn một truy vấn.
 * Reset xóa hết điều kiện và tải lại; Refresh tải lại với điều kiện hiện tại.
 */
@Component({
  selector: 'app-filter-bar',
  imports: [MatIconModule, MatTooltipModule],
  template: `
    <div class="fb" (keydown.enter)="onEnter($event)">
      <div class="fb__fields">
        <ng-content />
      </div>
      <div class="fb__actions">
        <button
          type="button"
          class="fb-btn fb-btn--primary"
          [disabled]="loading"
          (click)="search.emit()"
        >
          <mat-icon>search</mat-icon>
          <span>{{ searchLabel }}</span>
        </button>
        <button
          type="button"
          class="fb-btn"
          [disabled]="loading"
          matTooltip="Clear all filters"
          (click)="reset.emit()"
        >
          <mat-icon>filter_alt_off</mat-icon>
          <span>Reset</span>
        </button>
      </div>
    </div>
  `,
  styles: [
    `
      :host { display: block; flex: 0 0 auto; margin-bottom: 12px; }
      .fb {
        display: flex; align-items: flex-start; gap: 10px; flex-wrap: nowrap;
        padding: 10px 12px; background: var(--mms-surface); border: 1px solid var(--mms-border);
        border-radius: 12px; box-shadow: 0 1px 4px rgba(15, 23, 42, 0.03);
      }
      .fb__fields { flex: 1 1 auto; display: flex; align-items: center; gap: 8px; flex-wrap: wrap; min-width: 0; }
      .fb__actions { flex: 0 0 auto; display: inline-flex; align-items: center; gap: 6px; margin-left: auto; }
      .fb-btn {
        box-sizing: border-box; display: inline-flex; align-items: center; gap: 5px; height: 36px; padding: 0 12px;
        border: 1px solid var(--mms-border-strong); border-radius: 8px; background: #fff;
        color: var(--mms-text-secondary); font-size: 12.5px; font-weight: 600; cursor: pointer;
        transition: background 0.12s, border-color 0.12s;
      }
      .fb-btn mat-icon { font-size: 18px; width: 18px; height: 18px; }
      .fb-btn:hover:not(:disabled) { border-color: var(--mms-primary); color: var(--mms-primary-text); background: #f8fbff; }
      .fb-btn:disabled { opacity: 0.6; cursor: default; }
      .fb-btn--primary { background: var(--mms-primary); border-color: var(--mms-primary); color: #fff; padding: 0 16px; }
      .fb-btn--primary:hover:not(:disabled) { background: var(--mms-primary-hover); border-color: var(--mms-primary-hover); color: #fff; }
      .fb-btn--icon { width: 36px; padding: 0; justify-content: center; }
      @media (max-width: 900px) { .fb { flex-wrap: wrap; } }
    `,
  ],
})
export class FilterBarComponent {
  @Input() loading = false;
  @Input() searchLabel = 'Search';
  @Input() showRefresh = false;

  @Output() readonly search = new EventEmitter<void>();
  @Output() readonly reset = new EventEmitter<void>();
  @Output() readonly refresh = new EventEmitter<void>();

  /** Enter trong một ô nhập của thanh lọc tương đương bấm Search. */
  onEnter(event: Event): void {
    const target = event.target as HTMLElement | null;
    if (target?.tagName === 'INPUT') {
      event.preventDefault();
      this.search.emit();
    }
  }
}
