import { computed, Signal, signal } from '@angular/core';
import { PageEvent } from '@angular/material/paginator';

/**
 * Cắt trang tại chỗ cho một danh sách đã nạp sẵn (API trả về cả cụm, không có
 * phân trang phía máy chủ). Dùng chung với AutoRowsDirective: directive đo
 * khung rồi gọi `onAutoRows`, nhờ vậy trang không bao giờ phải cuộn dọc.
 *
 * Một màn có nhiều danh sách thì mỗi danh sách một thể hiện, thay vì nhân bản
 * cùng một mớ signal cho từng cái.
 */
export class PagedRows<T> {
  readonly pageIndex = signal(0);
  readonly pageSize = signal(8);
  readonly items: Signal<T[]>;

  constructor(private readonly source: Signal<readonly T[]>) {
    this.items = computed(() => {
      const size = this.pageSize();
      const start = this.pageIndex() * size;
      return this.source().slice(start, start + size);
    });
  }

  get length(): number {
    return this.source().length;
  }

  onPage(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
  }

  /** Số dòng vừa khung, do AutoRowsDirective tính ra. */
  onAutoRows(rows: number): void {
    this.pageSize.set(rows);
    const lastIndex = Math.max(0, Math.ceil(this.source().length / rows) - 1);
    if (this.pageIndex() > lastIndex) {
      this.pageIndex.set(lastIndex);
    }
  }
}
