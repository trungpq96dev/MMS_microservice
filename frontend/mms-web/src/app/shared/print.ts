/**
 * Đợi mọi ảnh trong phần .print-voucher (mã QR tải qua HttpClient thành blob URL)
 * có mặt trước khi gọi window.print(), để bản in không bị ô QR trống.
 * Quá hạn thì in luôn với những gì đã có.
 *
 * @param timeoutMs     Hạn chờ. Mặc định ~1.5 giây, đủ cho phiếu một vài mã QR;
 *                      in hàng loạt tem thì nên nới ra.
 * @param expectedImages Số ảnh QR trang in cần có. Bỏ trống thì chỉ đợi những
 *                      ảnh đã dựng xong - xem lý do ở chỗ tính `missing`.
 */
export function waitForPrintImages(timeoutMs = 1500, expectedImages = 0): Promise<void> {
  return new Promise((resolve) => {
    const deadline = Date.now() + timeoutMs;
    const check = (): void => {
      const images = Array.from(document.querySelectorAll<HTMLImageElement>('.print-voucher img'));
      // Chỉ đếm <img> đang có là chưa đủ: app-qr-code dựng một ô giữ chỗ và
      // chỉ thay bằng <img> sau khi blob về. Mã QR nào chưa tải xong thì
      // không có <img> nào để mà thấy "đang chờ", nên hàm sẽ tưởng xong việc
      // và in ra trang thiếu tem. Bên gọi truyền expectedImages để hàm đợi
      // cho đủ số ảnh rồi mới in.
      const missing = images.length < expectedImages;
      const pending = missing || images.some((img) => !img.complete || img.naturalWidth === 0);
      if (!pending || Date.now() > deadline) {
        resolve();
        return;
      }
      setTimeout(check, 100);
    };
    // Một nhịp cho Angular render ảnh vừa nhận blob.
    setTimeout(check, 50);
  });
}
