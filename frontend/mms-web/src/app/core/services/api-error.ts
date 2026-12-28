import { HttpErrorResponse } from '@angular/common/http';
import { ApiError } from '../models/paging.models';

/**
 * User-facing English messages mapped by backend business error codes (QĐ-05).
 * Mapped by `code` rather than parsing backend messages, so wording changes on the backend never break the UI.
 */
const MESSAGES: Record<string, string> = {
  NOT_FOUND: 'Requested data was not found.',
  FORBIDDEN: 'You do not have permission to perform this action.',
  UNAUTHORIZED: 'Your session is invalid.',
  CONFLICT: 'A data conflict occurred. Please try again.',
  CONCURRENCY_CONFLICT: 'This record was updated by another user. Please reload and try again.',
  INTERNAL_ERROR: 'An unexpected system error occurred.',
  INVALID_CREDENTIALS: 'Invalid username or password.',
  USER_INACTIVE: 'This account has been deactivated.',
  REFRESH_TOKEN_INVALID: 'Your session is no longer valid. Please sign in again.',
  REFRESH_TOKEN_EXPIRED: 'Your session has expired. Please sign in again.',
  DUPLICATE_CODE: 'This code already exists.',
  REFERENCED_BY_OTHERS: 'This record is currently referenced elsewhere.',
  INVALID_PACKING_SIZE: 'Invalid package size.',
  IDEMPOTENCY_KEY_REUSED: 'This request has already been processed.',

  // Phase 3 — picking. Users read these on a tablet in the warehouse,
  // so each message should clearly indicate the next action to take.
  REQUEST_NOT_PICKABLE: 'This request has not been approved by GPS and cannot be picked yet.',
  PICKING_ALREADY_CLAIMED: 'Another user is currently picking this request.',
  NOT_CLAIM_OWNER: 'You are not the owner of this picking session.',
  CLAIM_EXPIRED: 'The picking session has expired. Scan the Request QR again to continue.',
  NO_ACTIVE_CLAIM: 'Request not claimed yet. Scan the Request QR to begin.',
  PACKAGE_NOT_FOUND: 'No package found with this code.',
  PACKAGE_ALREADY_SCANNED: 'This package has already been scanned.',
  PACKAGE_NOT_AVAILABLE: 'This package is not available for issue.',
  PACKAGE_WRONG_WAREHOUSE: 'This package belongs to a different warehouse.',
  MATERIAL_NOT_IN_REQUEST: 'This material is not in the request.',
  EXCEEDS_REQUESTED: 'Quantity exceeds the requested amount.',
  INSUFFICIENT_STOCK: 'Insufficient inventory stock.',
  NOTHING_PICKED: 'Nothing has been scanned yet; cannot complete issue.',
  PICKING_INCOMPLETE: 'Some lines are not fully picked. Continue picking or short-close with a reason.',
  ALREADY_ISSUED: 'This request has already been issued.',
  SCAN_ALREADY_VOIDED: 'This scan has already been voided.',
  FIFO_VIOLATION: 'FIFO violation: you must pick from the oldest lot first.',
  LOOSE_EXCEEDS_PACK_SIZE: 'Loose quantity must be less than one full package. Scan full packages for the rest.',
  OPENED_PACKAGE_REQUIRED: 'Please scan the package you opened to pick the loose quantity.',
  REASON_REQUIRED: 'A reason is required for this action.',
};

/**
 * Chuẩn hóa lỗi mất kết nối / reverse proxy (status 0, 502, 503, 504) thành
 * `NETWORK_ERROR` để màn hình kho báo lỗi mạng rõ ràng thay vì thông báo chung.
 * Interceptor đã gắn `ngsw-bypass` cho mọi request API nên cuộc gọi realtime
 * luôn đi thẳng lên server, không bị service worker giữ lại.
 */
const GATEWAY_STATUSES = new Set([502, 503, 504]);

/** Converts an HttpErrorResponse into a normalized ApiError. */
export function toApiError(error: unknown): ApiError {
  if (!(error instanceof HttpErrorResponse)) {
    return { code: 'UNKNOWN', message: 'An unknown error occurred.', status: 0 };
  }

  if (error.status === 0 || GATEWAY_STATUSES.has(error.status)) {
    return {
      code: 'NETWORK_ERROR',
      message: 'Unable to connect to the server. Please check whether the API is running.',
      status: error.status,
    };
  }

  const problem = error.error ?? {};
  const code: string = problem.code ?? 'UNKNOWN';

  // Backend returns per-field details when validation fails.
  const fieldErrors: Record<string, string[]> | undefined = problem.errors ?? undefined;

  const firstFieldError = fieldErrors
    ? Object.values(fieldErrors).flat().find((m): m is string => typeof m === 'string')
    : undefined;

  return {
    code,
    status: error.status,
    // VALIDATION_FAILED cố ý không có trong MESSAGES: backend nói rõ sai chỗ nào.
    message: firstFieldError ?? MESSAGES[code] ?? problem.detail ?? 'The submitted data is invalid.',
    fieldErrors,
    extensions: problem,
  };
}
