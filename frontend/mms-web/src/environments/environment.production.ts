/**
 * Khi deploy, Frontend được phục vụ cùng origin với API (hoặc sau reverse proxy),
 * nên dùng đường dẫn tương đối.
 */
export const environment = {
  production: true,
  apiBaseUrl: '/api',
  appName: 'MMS GPS Demo',

  /**
   * Có bản mới thì tự nạp lại ngay, không hỏi.
   *
   * Bật cho bản demo: mỗi lần sửa xong phải cầm máy đi xóa dữ liệu trang mới
   * thấy thay đổi, vì service worker giữ bản cũ cho tới khi được kích hoạt.
   *
   * ĐƯA VÀO CHẠY THẬT THÌ ĐẶT LẠI false. Thủ kho đang quét dở nửa phiếu mà
   * màn hình tự nạp lại là mất chỗ đang đứng; lúc đó phải để họ tự bấm
   * "Reload" vào lúc vừa xong một phiếu.
   */
  autoUpdate: true,

  /** Khoảng cách giữa hai lần hỏi server xem có bản mới chưa (mili giây). */
  updateCheckIntervalMs: 60 * 1000,
};
