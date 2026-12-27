import { PackageItem } from '../core/models/inventory.models';

export interface PackageLabelLineInfo {
  lineNumber?: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  masterMaterialSize: number;
  requestedQuantity?: number;
  orderedQuantity?: number;
  warehouseCode?: string | null;
  binCode?: string | null;
}

export interface PackageLabelView {
  id: number;
  packageNumber: string;
  materialCode: string;
  materialName: string;
  quantity: number;
  packSize: number;
  uomCode: string;
  cartonIndex: number;
  cartonTotal: number;
  warehouseCode: string;
  binCode: string | null;
  isLoose?: boolean;
}

/**
 * Ghép danh sách kiện Expected/Available đã sinh với thông tin dòng hàng (size,
 * ĐVT, kho/bin) và đánh số thứ tự kiện 1/N, 2/N theo từng mã vật tư để in tem
 * chi tiết (Print Detail). Các dòng hàng lẻ (Loose item) chưa có kiện cũng được
 * bổ sung 1 tem riêng để đủ toàn bộ vật tư trong đơn.
 */
export function buildPackageLabelViews(
  packages: PackageItem[],
  lines: PackageLabelLineInfo[],
  fallbackWarehouseCode: string,
  fallbackBinCode: string | null,
  documentNumber?: string | null,
): PackageLabelView[] {
  const lineByMaterial = new Map<number, PackageLabelLineInfo>();
  for (const line of lines) {
    if (!lineByMaterial.has(line.materialId)) {
      lineByMaterial.set(line.materialId, line);
    }
  }

  const sorted = [...packages].sort((a, b) => a.packageNumber.localeCompare(b.packageNumber));
  const totals = new Map<number, number>();
  for (const p of sorted) {
    totals.set(p.materialId, (totals.get(p.materialId) ?? 0) + 1);
  }

  const seen = new Map<number, number>();
  const views: PackageLabelView[] = sorted.map((p) => {
    const idx = (seen.get(p.materialId) ?? 0) + 1;
    seen.set(p.materialId, idx);
    const line = lineByMaterial.get(p.materialId);

    return {
      id: p.id,
      packageNumber: p.packageNumber,
      materialCode: p.materialCode || line?.materialCode || '',
      materialName: p.materialName || line?.materialName || '',
      quantity: p.quantity,
      packSize: line && line.masterMaterialSize > 0 ? line.masterMaterialSize : p.quantity,
      uomCode: line?.uomCode || '',
      cartonIndex: idx,
      cartonTotal: totals.get(p.materialId) ?? 1,
      warehouseCode: p.warehouseCode || line?.warehouseCode || fallbackWarehouseCode,
      binCode: p.binCode || line?.binCode || fallbackBinCode,
      isLoose: false,
    };
  });

  if (documentNumber) {
    let looseSeq = 0;
    for (const line of lines) {
      if (seen.has(line.materialId)) {
        continue;
      }
      looseSeq++;
      const seqNo = line.lineNumber ?? looseSeq;
      const qty = line.requestedQuantity ?? line.orderedQuantity ?? 0;
      views.push({
        id: -1000 - seqNo,
        packageNumber: `${documentNumber}-L${String(seqNo).padStart(2, '0')}`,
        materialCode: line.materialCode,
        materialName: line.materialName,
        quantity: qty,
        packSize: 0,
        uomCode: line.uomCode,
        cartonIndex: 1,
        cartonTotal: 1,
        warehouseCode: line.warehouseCode || fallbackWarehouseCode,
        binCode: line.binCode ?? fallbackBinCode,
        isLoose: true,
      });
    }
  }

  return views;
}
