/**
 * Luật đếm của luồng quét mã part, bản sinh đôi của PartScan.StepFor bên
 * server. Client tính lại chỉ để hiện "mỗi lần quét: +20" trước khi quét; con
 * số ghi vào sổ vẫn là con số server trả về.
 */
export function partScanStep(packingRequired: boolean, masterMaterialSize: number): number {
  return packingRequired && masterMaterialSize > 0 ? masterMaterialSize : 1;
}

/** So mã part người ta vừa quét với mã trong đơn: bỏ khoảng trắng, bỏ hoa thường. */
export function sameMaterialCode(scanned: string, lineCode: string): boolean {
  return scanned.trim().toUpperCase() === lineCode.trim().toUpperCase();
}
