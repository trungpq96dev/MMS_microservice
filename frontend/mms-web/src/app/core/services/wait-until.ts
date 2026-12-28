import { EMPTY, Observable, catchError, exhaustMap, filter, take, takeUntil, timer } from 'rxjs';

/**
 * Hỏi lại cho tới khi dữ liệu theo kịp. Service khác xử lý qua event nên trễ khoảng một giây
 * sau khi thao tác đã thành công. Phát đúng một giá trị; quá `timeoutMs` thì kết thúc mà không phát gì.
 */
export function waitUntil<T>(
  fetch: () => Observable<T>,
  done: (value: T) => boolean,
  timeoutMs = 20_000,
): Observable<T> {
  return timer(400, 700).pipe(
    exhaustMap(() => fetch().pipe(catchError(() => EMPTY))),
    filter(done),
    take(1),
    takeUntil(timer(timeoutMs)),
  );
}
