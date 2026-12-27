import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateMaterialCategoryRequest,
  CreateShortageReasonRequest,
  CreateSupplierRequest,
  CreateUnitOfMeasureRequest,
  MaterialCategoryMaster,
  ShortageReason,
  ShortageReasonScope,
  Supplier,
  UnitOfMeasureMaster,
  UpdateMaterialCategoryRequest,
  UpdateShortageReasonRequest,
  UpdateSupplierRequest,
  UpdateUnitOfMeasureRequest,
} from '../models/master-data.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class MasterCatalogService {
  private readonly http = inject(HttpClient);
  private readonly suppliersUrl = `${environment.apiBaseUrl}/suppliers`;
  private readonly categoriesUrl = `${environment.apiBaseUrl}/material-categories`;
  private readonly uomsUrl = `${environment.apiBaseUrl}/units-of-measure`;
  private readonly shortageReasonsUrl = `${environment.apiBaseUrl}/shortage-reasons`;

  // --- Suppliers ---
  /** Lọc theo từng cột, thay cho một ô tìm kiếm gộp. */
  searchSuppliers(
    query: PagedQuery & {
      code?: string | null;
      name?: string | null;
      contactName?: string | null;
      email?: string | null;
      phone?: string | null;
    },
  ): Observable<PagedResult<Supplier>> {
    return this.http.get<PagedResult<Supplier>>(this.suppliersUrl, { params: toHttpParams(query) });
  }

  getSupplier(id: number): Observable<Supplier> {
    return this.http.get<Supplier>(`${this.suppliersUrl}/${id}`);
  }

  createSupplier(request: CreateSupplierRequest): Observable<Supplier> {
    return this.http.post<Supplier>(this.suppliersUrl, request);
  }

  updateSupplier(id: number, request: UpdateSupplierRequest): Observable<Supplier> {
    return this.http.put<Supplier>(`${this.suppliersUrl}/${id}`, request);
  }

  setSupplierActive(id: number, active: boolean): Observable<void> {
    return this.http.post<void>(
      `${this.suppliersUrl}/${id}/${active ? 'activate' : 'deactivate'}`,
      {},
    );
  }

  // --- Material Categories ---
  listCategories(): Observable<MaterialCategoryMaster[]> {
    return this.http.get<MaterialCategoryMaster[]>(this.categoriesUrl);
  }

  createCategory(request: CreateMaterialCategoryRequest): Observable<MaterialCategoryMaster> {
    return this.http.post<MaterialCategoryMaster>(this.categoriesUrl, request);
  }

  updateCategory(
    id: number,
    request: UpdateMaterialCategoryRequest,
  ): Observable<MaterialCategoryMaster> {
    return this.http.put<MaterialCategoryMaster>(`${this.categoriesUrl}/${id}`, request);
  }

  // --- Units of Measure ---
  listUnits(): Observable<UnitOfMeasureMaster[]> {
    return this.http.get<UnitOfMeasureMaster[]>(this.uomsUrl);
  }

  createUnit(request: CreateUnitOfMeasureRequest): Observable<UnitOfMeasureMaster> {
    return this.http.post<UnitOfMeasureMaster>(this.uomsUrl, request);
  }

  updateUnit(id: number, request: UpdateUnitOfMeasureRequest): Observable<UnitOfMeasureMaster> {
    return this.http.put<UnitOfMeasureMaster>(`${this.uomsUrl}/${id}`, request);
  }

  // --- Shortage Reasons (lý do thiếu hàng, dùng cho Picking & Receiving) ---
  /** Toàn bộ danh mục, kể cả dòng đã ngừng dùng — cho màn Master. */
  listShortageReasons(): Observable<ShortageReason[]> {
    return this.http.get<ShortageReason[]>(this.shortageReasonsUrl);
  }

  /** Chỉ lý do đang bật, lọc theo phạm vi — cho combobox trên tablet. */
  listActiveShortageReasons(scope?: ShortageReasonScope): Observable<ShortageReason[]> {
    return this.http.get<ShortageReason[]>(`${this.shortageReasonsUrl}/active`, {
      params: scope ? { scope } : undefined,
    });
  }

  createShortageReason(request: CreateShortageReasonRequest): Observable<ShortageReason> {
    return this.http.post<ShortageReason>(this.shortageReasonsUrl, request);
  }

  updateShortageReason(
    id: number,
    request: UpdateShortageReasonRequest,
  ): Observable<ShortageReason> {
    return this.http.put<ShortageReason>(`${this.shortageReasonsUrl}/${id}`, request);
  }
}
