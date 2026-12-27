/**
 * Đổi một ngày trên lịch (`yyyy-MM-dd` trong ô chọn ngày) thành mốc UTC để
 * gửi cho API.
 *
 * D31: các màn danh sách đang nối chuỗi `${ngày}T00:00:00Z`, tức là coi ngày
 * người dùng chọn là ngày UTC. Việt Nam ở GMT+7, nên chứng từ lập lúc 06:30
 * sáng ngày 10 được lưu là 23:30 UTC ngày 9: lọc "từ ngày 10" đánh rơi nó,
 * còn lọc "đến ngày 10" lại nhặt thêm bảy giờ đầu của ngày 11.
 *
 * Mốc phải tính theo giờ máy rồi mới đổi sang UTC. `new Date(y, m, d, ...)`
 * dựng đúng như thế, kể cả ở những vùng đổi giờ theo mùa.
 */

/** 00:00:00.000 giờ máy của ngày đã chọn, dạng ISO UTC. */
export function startOfLocalDayUtc(date: string | null | undefined): string | null {
  const parts = splitDate(date);

  if (!parts) {
    return null;
  }

  const [year, month, day] = parts;

  return new Date(year, month - 1, day, 0, 0, 0, 0).toISOString();
}

/** 23:59:59.999 giờ máy của ngày đã chọn, dạng ISO UTC. */
export function endOfLocalDayUtc(date: string | null | undefined): string | null {
  const parts = splitDate(date);

  if (!parts) {
    return null;
  }

  const [year, month, day] = parts;

  return new Date(year, month - 1, day, 23, 59, 59, 999).toISOString();
}

function splitDate(date: string | null | undefined): [number, number, number] | null {
  if (!date) {
    return null;
  }

  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(date);

  if (!match) {
    return null;
  }

  return [Number(match[1]), Number(match[2]), Number(match[3])];
}
