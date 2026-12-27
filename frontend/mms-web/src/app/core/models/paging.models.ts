/** Kết quả phân trang chuẩn, khớp PagedResult<T> ở Backend. */
export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
}

/** Tham số phân trang/lọc/sắp xếp gửi lên Backend. */
export interface PagedQuery {
  page?: number;
  pageSize?: number;
  search?: string | null;
  sortBy?: string | null;
  sortDir?: 'asc' | 'desc' | null;
  isActive?: boolean | null;
}

/** Lỗi đã chuẩn hóa từ ProblemDetails của Backend. */
export interface ApiError {
  /** Mã lỗi nghiệp vụ, ví dụ BUDGET_INSUFFICIENT. */
  code: string;
  message: string;
  status: number;
  /** Lỗi theo từng trường khi validation thất bại. */
  fieldErrors?: Record<string, string[]>;
  extensions?: Record<string, unknown>;
}
