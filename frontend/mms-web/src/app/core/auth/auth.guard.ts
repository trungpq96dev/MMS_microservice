import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { NotificationService } from '../services/notification.service';
import { AuthService } from './auth.service';

/** Chặn vào trang khi chưa đăng nhập. */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated()) {
    return true;
  }

  return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/**
 * Chặn theo role (dự phòng tương thích ngược). Backend vẫn kiểm quyền độc lập.
 */
export function roleGuard(...allowedRoles: readonly string[]): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const notifications = inject(NotificationService);

    if (auth.hasAnyRole(allowedRoles)) {
      return true;
    }

    notifications.error('You do not have permission to access this feature.');
    return router.createUrlTree(['/dashboard']);
  };
}

/**
 * Chặn route theo Permission.Code động (Menu.* / Action.*) đã cấu hình ở System -> Roles.
 * Nếu phiên cũ trong localStorage chưa có mảng permissions, fallback theo allowedRoles.
 */
export function permissionGuard(
  requiredPermissions: readonly string[],
  fallbackRoles?: readonly string[],
): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const notifications = inject(NotificationService);

    if (auth.hasPermissionsLoaded()) {
      if (auth.hasAnyPermission(requiredPermissions)) {
        return true;
      }
    } else if (!fallbackRoles || auth.hasAnyRole(fallbackRoles)) {
      return true;
    }

    notifications.error('You do not have permission to access this feature.');
    return router.createUrlTree(['/dashboard']);
  };
}
