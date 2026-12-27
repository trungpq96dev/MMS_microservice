import {
  DestroyRef,
  Directive,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
} from '@angular/core';

/**
 * Tính số dòng vừa đúng chiều cao còn lại của vùng bảng, rồi báo ra ngoài để
 * trang đặt lại pageSize. Nhờ vậy danh sách luôn khít khung nhìn và không trang
 * nào phải cuộn dọc.
 *
 * Dùng kèm `.page--fit` + `.table-card--fit` + `.table-scroll--fit`:
 *
 *   <div class="table-scroll table-scroll--fit" appAutoRows (autoRows)="onAutoRows($event)">
 *
 * Dòng trong bảng không cao bằng nhau (ô nhiều chữ thì xuống dòng), nên không
 * đoán được số dòng ngay từ lần đo đầu. Cách làm: đo chiều cao trung bình của
 * những dòng đang hiện, ước lượng, rồi sửa dần theo chỗ thừa / chỗ thiếu thật.
 * Khi đã biết một con số làm tràn khung thì nhớ lại làm trần, để không nhảy
 * qua nhảy lại giữa hai giá trị.
 */
@Directive({
  selector: '[appAutoRows]',
})
export class AutoRowsDirective {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);

  /** Chiều cao một dòng khi bảng còn rỗng, chưa đo được từ DOM. */
  readonly fallbackRowHeight = input(48, { alias: 'autoRowHeight' });

  /** Số dòng tối thiểu, để màn hình thấp vẫn còn cái mà nhìn. */
  readonly minRows = input(3);

  /**
   * Số bản ghi trang đang hiện (pageSize). Có bảng vẽ hai thẻ <tr> cho một bản
   * ghi (dòng chi tiết mở rộng), đếm thẻ <tr> sẽ ra gấp đôi và tính sai. Truyền
   * pageSize vào đây thì luôn quy đúng về bản ghi.
   */
  readonly currentRows = input<number | null>(null, { alias: 'autoRowsCurrent' });

  readonly autoRows = output<number>();

  private emitted = 0;
  /** Số dòng lớn nhất còn vừa khung, học được từ lần bị tràn gần nhất. */
  private ceiling = Number.POSITIVE_INFINITY;
  private lastHeight = 0;
  private scheduled = false;
  /** Số lần đã báo kể từ lần khung đổi cỡ gần nhất, để chặn đếm tới đếm lui. */
  private emitsSinceResize = 0;

  constructor() {
    afterNextRender(() => this.watch());
  }

  private watch(): void {
    const el = this.host.nativeElement;

    if (typeof ResizeObserver !== 'undefined') {
      const resize = new ResizeObserver(() => {
        // Khung đổi cỡ thì trần cũ hết giá trị, phải học lại từ đầu.
        if (el.clientHeight !== this.lastHeight) {
          this.lastHeight = el.clientHeight;
          this.ceiling = Number.POSITIVE_INFINITY;
          this.emitsSinceResize = 0;
        }
        this.schedule();
      });
      resize.observe(el);
      this.destroyRef.onDestroy(() => resize.disconnect());
    }

    if (typeof MutationObserver !== 'undefined') {
      const mutation = new MutationObserver(() => this.schedule());
      mutation.observe(el, { childList: true, subtree: true });
      this.destroyRef.onDestroy(() => mutation.disconnect());
    }

    this.schedule();
  }

  /** Gộp nhiều lần báo đổi trong cùng một khung hình thành một lần đo. */
  private schedule(): void {
    if (this.scheduled) {
      return;
    }
    this.scheduled = true;
    // setTimeout chứ không phải requestAnimationFrame: tab ở chế độ nền thì
    // rAF không chạy, và trang sẽ đứng nguyên số dòng mặc định.
    setTimeout(() => {
      this.scheduled = false;
      this.measure();
    });
  }

  private measure(): void {
    const el = this.host.nativeElement;
    const head = el.querySelector('thead');
    const headHeight = head instanceof HTMLElement ? head.offsetHeight : 0;
    const available = el.clientHeight - headHeight;
    if (available <= 0) {
      return;
    }

    // Số bản ghi đang vẽ. Trang cuối (hoặc danh sách ngắn) vẽ ít hơn pageSize,
    // lấy pageSize mà tính thì chiều cao mỗi dòng bị chia nhỏ đi và bảng tràn.
    const domRows = Array.from(el.querySelectorAll('tbody tr')).filter(
      (tr) => tr instanceof HTMLElement && tr.offsetHeight > 0,
    ).length;
    const current = this.currentRows();
    const rendered = current == null ? domRows : domRows > 0 ? Math.min(current, domRows) : current;
    const bodyHeight = Math.max(this.contentHeight(el) - headHeight, 0);

    // Chưa có dòng nào: ước lượng thô bằng chiều cao mặc định, và chỉ một lần.
    // Bảng rỗng thì không có gì để đo, báo tiếp chỉ làm trang gọi lại API.
    if (rendered === 0 || bodyHeight === 0) {
      if (this.emitted === 0) {
        this.publish(Math.floor(available / this.fallbackRowHeight()));
      }
      return;
    }

    // Đang tràn: ước lượng thẳng số dòng vừa khung thay vì bớt từng dòng một,
    // mỗi lần bớt là một lần gọi lại API. Nhớ con số đã tràn làm trần.
    if (bodyHeight > available && rendered > this.minRows()) {
      this.ceiling = rendered - 1;
      this.publish(Math.floor(available / Math.max(bodyHeight / rendered, 24)));
      return;
    }

    const rowHeight = Math.max(bodyHeight / rendered, 24);
    const leftover = available - bodyHeight;

    // Còn thừa chỗ cho ít nhất một dòng nữa thì thêm vào.
    if (leftover >= rowHeight) {
      this.publish(rendered + Math.floor(leftover / rowHeight));
      return;
    }

    // Vừa khít: chỉ chỉnh khi ước lượng lệch hẳn (đổi cỡ cửa sổ chẳng hạn).
    this.publish(Math.floor(available / rowHeight));
  }

  /**
   * Chiều cao thật của nội dung trong khung. Không dùng scrollHeight được:
   * nội dung ngắn hơn khung thì scrollHeight vẫn trả về bằng khung, nên không
   * biết còn thừa bao nhiêu chỗ mà xếp thêm.
   */
  private contentHeight(el: HTMLElement): number {
    const top = el.getBoundingClientRect().top;
    let bottom = top;
    for (const child of Array.from(el.children)) {
      if (child instanceof HTMLElement) {
        bottom = Math.max(bottom, child.getBoundingClientRect().bottom);
      }
    }
    // Đang tràn thì scrollHeight mới là con số thật: nó tính cả lề dưới của
    // phần tử cuối, thứ mà đo theo mép dưới từng con bỏ sót.
    const overflow = el.scrollHeight > el.clientHeight ? el.scrollHeight : 0;
    return Math.max(bottom - top, overflow);
  }

  /** Nhiều nhất bấy nhiêu lần chỉnh cho một cỡ khung; quá thì coi như đã ổn. */
  private static readonly MAX_EMITS = 8;

  private publish(rows: number): void {
    const next = Math.max(this.minRows(), Math.min(rows, this.ceiling));
    if (next === this.emitted || !Number.isFinite(next)) {
      return;
    }
    // Chốt lại khi đã chỉnh quá nhiều lần mà chưa đứng số: thà hơi lệch còn hơn
    // nhảy qua nhảy lại giữa hai giá trị và gọi API không dứt.
    if (this.emitsSinceResize >= AutoRowsDirective.MAX_EMITS) {
      return;
    }
    this.emitsSinceResize += 1;
    this.emitted = next;
    this.autoRows.emit(next);
    // Đo lại sau khi báo số mới. Có trường hợp số đổi mà khung không đổi gì
    // (danh sách ngắn hơn số dòng mỗi trang), không có thay đổi DOM nào để
    // MutationObserver bắt, mà con số vừa báo thì vẫn còn tràn.
    this.schedule();
  }
}
