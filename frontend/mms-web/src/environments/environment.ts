/**
 * Mặc định cho môi trường phát triển (ng serve).
 * Khi build production, angular.json thay file này bằng environment.production.ts.
 */
export const environment = {
  production: false,
  /**
   * ng serve proxy /api sang http://localhost:5080 (proxy.conf.json), nên gọi tương đối.
   * Nhờ vậy khi mở từ tablet/máy quét qua LAN hoặc HTTPS, API vẫn cùng origin:
   * không dính CORS, không bị chặn mixed content.
   */
  apiBaseUrl: '/api',
  appName: 'MMS GPS Demo',

  /** Xem chú thích ở environment.production.ts. */
  autoUpdate: false,
  updateCheckIntervalMs: 60 * 60 * 1000,
};
