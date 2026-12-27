import { HttpErrorResponse, HttpEvent, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, Subject, catchError, switchMap, take, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { DeviceService } from '../services/device.service';

/** Các endpoint không gắn token và không thử refresh. */
const ANONYMOUS_PATHS = ['/auth/login', '/auth/refresh'];

/** Tránh nhiều request cùng lúc kích hoạt nhiều lần refresh. */
let refreshInProgress = false;

/**
 * Kết quả của lần refresh đang chạy, cho các request đang xếp hàng.
 *
 * Là Subject chứ không phải BehaviorSubject vì nó phải báo được cả thất bại:
 * refresh hỏng mà chỉ im lặng thì mọi request đang chờ treo vĩnh viễn — người
 * dùng thấy màn hình quay mãi không có lỗi nào. Mỗi lần refresh dùng một
 * Subject mới, vì Subject đã error thì không dùng lại được.
 */
let refreshOutcome$: Subject<string> | null = null;

/**
 * Gắn JWT và X-Device-Id vào mọi request.
 *
 * Gặp 401 thì thử refresh đúng một lần rồi phát lại request; các request khác
 * đang chờ sẽ dùng chung token mới thay vì mỗi cái gọi refresh một lần — quan
 * trọng vì Backend xoay vòng refresh token và coi việc dùng lại token đã thu
 * hồi là dấu hiệu bị lộ.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const device = inject(DeviceService);
  const router = inject(Router);

  const withHeaders = decorate(request, auth.accessToken, device.deviceId);
  const isAnonymous = ANONYMOUS_PATHS.some((path) => request.url.includes(path));

  return next(withHeaders).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || isAnonymous) {
        return throwError(() => error);
      }

      if (!auth.refreshToken) {
        auth.clearSession();
        void router.navigate(['/login']);
        return throwError(() => error);
      }

      return handleUnauthorized(withHeaders, next, auth, device, router);
    }),
  );
};

function handleUnauthorized(
  request: HttpRequest<unknown>,
  next: (req: HttpRequest<unknown>) => Observable<HttpEvent<unknown>>,
  auth: AuthService,
  device: DeviceService,
  router: Router,
): Observable<HttpEvent<unknown>> {
  const pending = refreshOutcome$;

  if (refreshInProgress && pending) {
    // Đợi lần refresh đang chạy rồi phát lại bằng token mới. Nếu lần đó hỏng,
    // Subject error và lỗi chuyển tiếp xuống đây thay vì treo.
    return pending.pipe(
      take(1),
      switchMap((token) => next(decorate(request, token, device.deviceId))),
    );
  }

  refreshInProgress = true;
  const outcome$ = new Subject<string>();
  refreshOutcome$ = outcome$;

  return auth.refresh().pipe(
    // catchError đặt TRƯỚC switchMap nên chỉ bắt lỗi của chính lệnh refresh.
    // Để sau switchMap thì nó bắt luôn lỗi của request được phát lại, và một
    // lỗi nghiệp vụ bình thường (422 chẳng hạn) cũng đá người dùng ra ngoài.
    catchError((refreshError: unknown) => {
      refreshInProgress = false;
      refreshOutcome$ = null;
      outcome$.error(refreshError);

      // Chỉ bỏ phiên khi server thật sự từ chối refresh token. Mất mạng hay
      // backend 5xx thì giữ nguyên phiên: người ở kho đi qua chỗ sóng yếu
      // không có lý do gì phải đăng nhập lại.
      if (refreshError instanceof HttpErrorResponse && refreshError.status === 401) {
        auth.clearSession();
        void router.navigate(['/login']);
      }

      return throwError(() => refreshError);
    }),
    switchMap((response) => {
      refreshInProgress = false;
      refreshOutcome$ = null;
      outcome$.next(response.accessToken);
      outcome$.complete();

      return next(decorate(request, response.accessToken, device.deviceId));
    }),
  );
}

function decorate(
  request: HttpRequest<unknown>,
  token: string | null,
  deviceId: string,
): HttpRequest<unknown> {
  const headers: Record<string, string> = { 'X-Device-Id': deviceId };

  if (token) {
    headers['Authorization'] = `Bearer ${token}`;
  }

  // Để service worker tránh xa đường gọi API. Không có header này thì lúc mất
  // mạng ngsw-worker trả 504 tự chế thay cho lỗi mạng, và lần quét bị coi là
  // backend từ chối nên không vào hàng đợi offline (xem api-error.ts).
  if (isApiRequest(request.url)) {
    headers['ngsw-bypass'] = 'true';
  }

  return request.clone({ setHeaders: headers });
}

/** apiBaseUrl là '/api', nhưng request có thể đi qua URL tuyệt đối cùng origin. */
function isApiRequest(url: string): boolean {
  const base = environment.apiBaseUrl;

  if (url.startsWith(base)) {
    return true;
  }

  try {
    return new URL(url, document.baseURI).pathname.startsWith(base);
  } catch {
    return false;
  }
}
