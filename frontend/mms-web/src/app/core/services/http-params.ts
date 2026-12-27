import { HttpParams } from '@angular/common/http';

/** Bỏ qua null/undefined/chuỗi rỗng để URL không đầy tham số vô nghĩa. */
export function toHttpParams(source: object): HttpParams {
  let params = new HttpParams();

  for (const [key, value] of Object.entries(source)) {
    if (value === null || value === undefined || value === '') {
      continue;
    }
    params = params.set(key, String(value));
  }

  return params;
}
