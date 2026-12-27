import { HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { tap } from 'rxjs';
import { NotificationService } from '../services/notification.service';

const MUTATION_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

/**
 * Đọc header X-Affected-Rows trả về từ Backend sau mọi lệnh Create/Edit/Delete/Merge
 * để NotificationService hiển thị chính xác số bản ghi đã thay đổi ra màn hình.
 */
export const affectedRowsInterceptor: HttpInterceptorFn = (req, next) => {
  if (!MUTATION_METHODS.has(req.method.toUpperCase())) {
    return next(req);
  }

  const notifications = inject(NotificationService);

  return next(req).pipe(
    tap((event) => {
      if (event instanceof HttpResponse) {
        const raw = event.headers.get('X-Affected-Rows');
        if (raw) {
          const count = Number.parseInt(raw, 10);
          if (Number.isFinite(count) && count > 0) {
            notifications.setLastAffectedRows(count);
          }
        }
      }
    }),
  );
};
