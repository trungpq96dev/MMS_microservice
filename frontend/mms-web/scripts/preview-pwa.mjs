/**
 * Phục vụ bản build production qua HTTPS trên LAN để thử PWA trên máy quét.
 *
 * Vì sao cần script riêng: `ng serve` chạy bản development, mà service worker
 * cố tình tắt ở development (xem app.config.ts) — mở `npm run start:lan` thì
 * không bao giờ thấy manifest, không cài được về màn hình chính, không có
 * cache offline. Muốn thử đúng thứ sẽ chạy ở kho thì phải build rồi phục vụ
 * file tĩnh, và phải qua HTTPS: trình duyệt chỉ cho đăng ký service worker ở
 * ngữ cảnh an toàn (HTTPS hoặc localhost).
 *
 * Dùng lại cặp chứng chỉ tự ký của `start:lan` (.certs/). Máy quét sẽ báo
 * "Your connection is not private" ở lần đầu — bấm Advanced > Proceed.
 *
 *   npm run preview:pwa
 *
 * Đây là công cụ thử, không phải cách triển khai thật: khi deploy, API .NET
 * phục vụ luôn thư mục dist cùng origin.
 */
import { createServer } from 'node:https';
import { readFileSync, existsSync, statSync } from 'node:fs';
import { join, extname, normalize } from 'node:path';
import { networkInterfaces } from 'node:os';
import { fileURLToPath } from 'node:url';

const HERE = fileURLToPath(new URL('.', import.meta.url));
const ROOT = join(HERE, '..', 'dist', 'mms-web', 'browser');
const CERT = join(HERE, '..', '.certs');
const PORT = Number(process.env.PORT ?? 4443);

const TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.webmanifest': 'application/manifest+json; charset=utf-8',
  '.png': 'image/png',
  '.svg': 'image/svg+xml',
  '.ico': 'image/x-icon',
  '.woff2': 'font/woff2',
  '.woff': 'font/woff',
  '.map': 'application/json; charset=utf-8',
};

if (!existsSync(ROOT)) {
  console.error(`Chưa có bản build ở ${ROOT}. Chạy "npm run build" trước.`);
  process.exit(1);
}

if (!existsSync(join(CERT, 'localhost.pem'))) {
  console.error(`Thiếu chứng chỉ ở ${CERT}. Xem cấu hình "lan" trong angular.json.`);
  process.exit(1);
}

const server = createServer(
  {
    cert: readFileSync(join(CERT, 'localhost.pem')),
    key: readFileSync(join(CERT, 'localhost.key')),
  },
  (req, res) => {
    const urlPath = decodeURIComponent(req.url.split('?')[0]);

    // Chặn đi ngược ra ngoài thư mục dist.
    const safe = normalize(urlPath).replace(/^(\.\.[/\\])+/, '');
    let file = join(ROOT, safe === '/' ? 'index.html' : safe);

    if (!file.startsWith(ROOT)) {
      res.writeHead(403).end('Forbidden');
      return;
    }

    // Đường dẫn của router (/barcode-picking) không có file thật: trả index.html.
    if (!existsSync(file) || statSync(file).isDirectory()) {
      file = join(ROOT, 'index.html');
    }

    const body = readFileSync(file);
    const ext = extname(file).toLowerCase();

    /*
     * Chỉ file có hash nội dung trong tên (main-GM2UQ4UD.js) mới được cache
     * vĩnh viễn: nội dung đổi thì tên đổi theo.
     *
     * Mọi file tên cố định — index.html, ngsw.json, ngsw-worker.js,
     * manifest.webmanifest, icon — phải hỏi lại server mỗi lần. Để trình duyệt
     * cache chúng là cách chắc chắn nhất khiến máy quét kẹt ở bản cũ: nó không
     * bao giờ biết có bản mới để mà tải.
     */
    const hashed = /-[A-Z0-9]{8}\.[a-z0-9]+$/.test(file);

    res.writeHead(200, {
      'Content-Type': TYPES[ext] ?? 'application/octet-stream',
      'Content-Length': body.length,
      'Cache-Control': hashed ? 'public, max-age=31536000, immutable' : 'no-cache',
    });

    res.end(body);
  },
);

server.listen(PORT, '0.0.0.0', () => {
  const addresses = Object.values(networkInterfaces())
    .flat()
    .filter((net) => net && net.family === 'IPv4' && !net.internal)
    .map((net) => net.address);

  console.log(`\n  Bản production + service worker đang chạy:\n`);
  console.log(`    https://localhost:${PORT}`);

  for (const address of addresses) {
    console.log(`    https://${address}:${PORT}   <- nhập địa chỉ này trên máy quét`);
  }

  console.log(`\n  Ctrl+C để dừng.\n`);
});
