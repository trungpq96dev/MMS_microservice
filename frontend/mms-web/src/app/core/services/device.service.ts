import { Injectable } from '@angular/core';
import { newUuid } from '../utils/uuid';

const DEVICE_ID_KEY = 'mms.deviceId';

/**
 * Định danh thiết bị, gửi kèm mọi request qua header X-Device-Id và được ghi
 * vào audit log (spec 13.1). Chỉ để truy vết, không dùng để phân quyền.
 */
@Injectable({ providedIn: 'root' })
export class DeviceService {
  readonly deviceId = this.loadOrCreate();

  private loadOrCreate(): string {
    try {
      const existing = localStorage.getItem(DEVICE_ID_KEY);
      if (existing) {
        return existing;
      }

      const generated = `web-${newUuid()}`;
      localStorage.setItem(DEVICE_ID_KEY, generated);
      return generated;
    } catch {
      // Trình duyệt chặn localStorage (chế độ riêng tư): vẫn chạy được, chỉ là
      // mỗi lần tải trang lại sinh id mới.
      return `web-${newUuid()}`;
    }
  }
}
