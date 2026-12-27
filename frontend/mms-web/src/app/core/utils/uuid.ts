/**
 * Sinh UUID v4 không phụ thuộc `crypto.randomUUID`.
 *
 * `crypto.randomUUID` chỉ tồn tại trong secure context: HTTPS, hoặc
 * `localhost`. Mở app bằng `http://192.168.x.x:8080` từ máy khác trong mạng
 * nội bộ — đúng cách mọi người dùng thử trước khi có chứng chỉ — thì nó
 * `undefined`, và mọi chỗ gọi nó văng ngay: đăng nhập hỏng vì DeviceService
 * cần một id, quét kiện hỏng vì mỗi lần quét cần một scanId.
 *
 * `crypto.getRandomValues` thì có ở cả HTTP, nên dựng UUID v4 từ nó là đủ.
 * Chỉ khi không có cả hai mới hạ xuống `Math.random()` — không đủ mạnh cho
 * việc cần bí mật, nhưng ở đây id chỉ để phân biệt hai lần quét, và thà có
 * một id hơi yếu còn hơn không quét được.
 */
export function newUuid(): string {
  const webCrypto = globalThis.crypto as Crypto | undefined;

  if (typeof webCrypto?.randomUUID === 'function') {
    return webCrypto.randomUUID();
  }

  const bytes = new Uint8Array(16);

  if (typeof webCrypto?.getRandomValues === 'function') {
    webCrypto.getRandomValues(bytes);
  } else {
    for (let i = 0; i < bytes.length; i++) {
      bytes[i] = Math.floor(Math.random() * 256);
    }
  }

  // Phiên bản 4, biến thể RFC 4122.
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;

  const hex: string[] = [];

  for (let i = 0; i < bytes.length; i++) {
    hex.push(bytes[i].toString(16).padStart(2, '0'));
  }

  return (
    hex.slice(0, 4).join('') +
    '-' +
    hex.slice(4, 6).join('') +
    '-' +
    hex.slice(6, 8).join('') +
    '-' +
    hex.slice(8, 10).join('') +
    '-' +
    hex.slice(10, 16).join('')
  );
}
