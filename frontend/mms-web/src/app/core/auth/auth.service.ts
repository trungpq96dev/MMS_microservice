import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, from, of, switchMap, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthResponse, CurrentUser, LoginRequest, RoleCodes } from '../models/auth.models';

const ACCESS_TOKEN_KEY = 'mms.accessToken';
const REFRESH_TOKEN_KEY = 'mms.refreshToken';
const USER_KEY = 'mms.user';
/** Hạn của hai token, để tab vào sau dựng lại trọn vẹn AuthResponse đã lưu. */
const ACCESS_EXPIRES_KEY = 'mms.accessTokenExpiresAt';
const REFRESH_EXPIRES_KEY = 'mms.refreshTokenExpiresAt';

/** Tên khóa Web Locks: cả trình duyệt chỉ xoay vòng refresh token một lần. */
const REFRESH_LOCK = 'mms.auth.refresh';

/**
 * Phiên đăng nhập phía client kèm tập Permission động (Menu & Nút bấm) từ dbo.RolePermissions.
 * Backend vẫn luôn kiểm tra quyền độc lập trên từng API.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly accessTokenSignal = signal<string | null>(this.read(ACCESS_TOKEN_KEY));
  private readonly refreshTokenSignal = signal<string | null>(this.read(REFRESH_TOKEN_KEY));
  private readonly userSignal = signal<CurrentUser | null>(this.readUser());

  readonly user = this.userSignal.asReadonly();
  readonly isAuthenticated = computed(() => this.accessTokenSignal() !== null);
  readonly roles = computed(() => this.userSignal()?.roles ?? []);
  readonly permissions = computed(() => new Set(this.userSignal()?.permissions ?? []));
  readonly hasPermissionsLoaded = computed(() => Array.isArray(this.userSignal()?.permissions));

  constructor() {
    // Tab khác đăng nhập, đăng xuất hay xoay vòng token: `storage` chỉ bắn
    // sang CÁC TAB KHÁC, nên đây đúng là cách biết mình đang cầm bản cũ.
    if (typeof window !== 'undefined') {
      window.addEventListener('storage', (event) => {
        if (
          event.key === null ||
          event.key === ACCESS_TOKEN_KEY ||
          event.key === REFRESH_TOKEN_KEY ||
          event.key === USER_KEY
        ) {
          this.syncFromStorage();
        }
      });
    }
  }

  get accessToken(): string | null {
    return this.accessTokenSignal();
  }

  get refreshToken(): string | null {
    return this.refreshTokenSignal();
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${environment.apiBaseUrl}/auth/login`, request)
      .pipe(tap((response) => this.store(response)));
  }

  /**
   * Xoay vòng refresh token, một lần cho cả trình duyệt.
   *
   * Backend chỉ cho mỗi refresh token xoay vòng đúng một lần (C21). Hai tab
   * cùng hết hạn access token sẽ cùng gửi một refresh token: tab chậm hơn nhận
   * 401 và đá người dùng ra màn đăng nhập, dù phiên vẫn còn sống.
   *
   * Khóa `navigator.locks` xếp hàng hai tab lại. Tab vào sau đọc lại
   * localStorage trước khi gọi server: thấy token đã khác token mình cầm lúc
   * chờ nghĩa là tab kia vừa xoay vòng xong, nên dùng luôn kết quả ấy.
   *
   * `navigator.locks` chỉ có trên HTTPS và localhost. Mở bằng IP LAN qua HTTP
   * thì không có nó, nên vẫn giữ nhánh gọi thẳng — kém hơn, nhưng không hỏng.
   */
  refresh(): Observable<AuthResponse> {
    const held = this.refreshTokenSignal();
    const locks = navigator.locks;

    if (!locks) {
      return this.requestRefresh();
    }

    const underLock = async (): Promise<AuthResponse | null> =>
      await locks.request(REFRESH_LOCK, async () => {
        // Tới lượt mình: token trong localStorage có thể đã mới.
        this.syncFromStorage();

        const current = this.refreshTokenSignal();

        return current && current !== held ? this.sessionFromStorage() : null;
      });

    return from(underLock()).pipe(
      switchMap((reused) => (reused ? of(reused) : this.requestRefresh())),
    );
  }

  private requestRefresh(): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${environment.apiBaseUrl}/auth/refresh`, {
        refreshToken: this.refreshTokenSignal(),
      })
      .pipe(tap((response) => this.store(response)));
  }

  /**
   * Đọc lại phiên từ localStorage.
   *
   * Signal chỉ sống trong tab của nó, còn localStorage là của cả trình duyệt:
   * tab kia đăng nhập lại hay xoay vòng token thì tab này vẫn cầm bản cũ cho
   * tới khi hỏi lại.
   */
  /**
   * Dựng lại AuthResponse từ những gì tab kia đã lưu, hoặc `null` nếu thiếu
   * mảnh nào — thiếu thì cứ gọi server, an toàn hơn là đoán.
   */
  private sessionFromStorage(): AuthResponse | null {
    const accessToken = this.accessTokenSignal();
    const refreshToken = this.refreshTokenSignal();
    const user = this.userSignal();
    const accessTokenExpiresAt = this.read(ACCESS_EXPIRES_KEY);
    const refreshTokenExpiresAt = this.read(REFRESH_EXPIRES_KEY);

    if (!accessToken || !refreshToken || !user || !accessTokenExpiresAt || !refreshTokenExpiresAt) {
      return null;
    }

    return { accessToken, accessTokenExpiresAt, refreshToken, refreshTokenExpiresAt, user };
  }

  private syncFromStorage(): void {
    this.accessTokenSignal.set(this.read(ACCESS_TOKEN_KEY));
    this.refreshTokenSignal.set(this.read(REFRESH_TOKEN_KEY));
    this.userSignal.set(this.readUser());
  }

  /** Đồng bộ lại hồ sơ & ma trận quyền mới nhất từ Backend (khi Admin vừa đổi phân quyền Role). */
  refreshMe(): void {
    if (!this.isAuthenticated()) {
      return;
    }

    this.http.get<CurrentUser>(`${environment.apiBaseUrl}/auth/me`).subscribe({
      next: (me) => {
        this.userSignal.set(me);
        try {
          localStorage.setItem(USER_KEY, JSON.stringify(me));
        } catch {
          /* ignore */
        }
      },
      error: () => undefined,
    });
  }

  /** Thu hồi refresh token ở Backend rồi xóa phiên local. */
  /** @param returnUrl Màn hình quay về sau khi đăng nhập lại (máy quét về /barcode-picking thay vì Dashboard). */
  logout(returnUrl?: string): void {
    const refreshToken = this.refreshTokenSignal();

    if (refreshToken) {
      this.http
        .post(`${environment.apiBaseUrl}/auth/logout`, { refreshToken })
        .subscribe({ error: () => undefined });
    }

    this.clearSession();
    void this.router.navigate(['/login'], returnUrl ? { queryParams: { returnUrl } } : undefined);
  }

  /** Xóa phiên mà không gọi Backend (dùng khi token đã hết hiệu lực). */
  clearSession(): void {
    this.accessTokenSignal.set(null);
    this.refreshTokenSignal.set(null);
    this.userSignal.set(null);

    [
      ACCESS_TOKEN_KEY,
      REFRESH_TOKEN_KEY,
      USER_KEY,
      ACCESS_EXPIRES_KEY,
      REFRESH_EXPIRES_KEY,
    ].forEach((key) => {
      try {
        localStorage.removeItem(key);
      } catch {
        /* localStorage bị chặn: bỏ qua */
      }
    });
  }

  hasRole(role: string): boolean {
    return this.roles().includes(role);
  }

  hasAnyRole(roles: readonly string[]): boolean {
    return roles.some((role) => this.roles().includes(role));
  }

  hasPermission(code: string): boolean {
    if (this.hasRole(RoleCodes.Admin)) {
      return true;
    }
    return this.permissions().has(code);
  }

  hasAnyPermission(codes: readonly string[]): boolean {
    if (this.hasRole(RoleCodes.Admin)) {
      return true;
    }
    const set = this.permissions();
    return codes.some((c) => set.has(c));
  }

  private store(response: AuthResponse): void {
    this.accessTokenSignal.set(response.accessToken);
    this.refreshTokenSignal.set(response.refreshToken);
    this.userSignal.set(response.user);

    try {
      localStorage.setItem(ACCESS_TOKEN_KEY, response.accessToken);
      localStorage.setItem(REFRESH_TOKEN_KEY, response.refreshToken);
      localStorage.setItem(USER_KEY, JSON.stringify(response.user));
      localStorage.setItem(ACCESS_EXPIRES_KEY, response.accessTokenExpiresAt);
      localStorage.setItem(REFRESH_EXPIRES_KEY, response.refreshTokenExpiresAt);
    } catch {
      /* localStorage bị chặn: phiên chỉ sống trong tab hiện tại */
    }
  }

  private read(key: string): string | null {
    try {
      return localStorage.getItem(key);
    } catch {
      return null;
    }
  }

  private readUser(): CurrentUser | null {
    const raw = this.read(USER_KEY);
    if (!raw) {
      return null;
    }

    try {
      return JSON.parse(raw) as CurrentUser;
    } catch {
      return null;
    }
  }
}
