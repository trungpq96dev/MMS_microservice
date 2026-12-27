import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateMaterialRequest,
  MaterialDetail,
  MaterialListItem,
  UpdateMaterialRequest,
} from '../models/master-data.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class MaterialsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/materials`;

  search(
    query: PagedQuery,
    filters: {
      categoryId?: number | null;
      warehouseId?: number | null;
      supplierId?: number | null;
      allowSizeRounding?: boolean | null;
      materialRoutingType?: string | null;
      /** Lọc theo từng cột, thay cho một ô tìm kiếm gộp. */
      materialCode?: string | null;
      materialName?: string | null;
      onlyValid?: boolean | null;
    } = {},
  ): Observable<PagedResult<MaterialListItem>> {
    return this.http.get<PagedResult<MaterialListItem>>(this.baseUrl, {
      params: toHttpParams({ ...query, ...filters }),
    });
  }

  getById(id: number): Observable<MaterialDetail> {
    return this.http.get<MaterialDetail>(`${this.baseUrl}/${id}`);
  }

  create(request: CreateMaterialRequest): Observable<MaterialDetail> {
    return this.http.post<MaterialDetail>(this.baseUrl, request);
  }

  update(id: number, request: UpdateMaterialRequest): Observable<MaterialDetail> {
    return this.http.put<MaterialDetail>(`${this.baseUrl}/${id}`, request);
  }

  setActive(id: number, isActive: boolean): Observable<void> {
    const action = isActive ? 'activate' : 'deactivate';
    return this.http.post<void>(`${this.baseUrl}/${id}/${action}`, {});
  }

  getUomConversions(materialId: number): Observable<import('../models/master-data.models').MaterialUomConversion[]> {
    return this.http.get<import('../models/master-data.models').MaterialUomConversion[]>(
      `${this.baseUrl}/${materialId}/uom-conversions`,
    );
  }

  upsertUomConversion(
    materialId: number,
    request: import('../models/master-data.models').UpsertMaterialUomConversionRequest,
  ): Observable<import('../models/master-data.models').MaterialUomConversion[]> {
    return this.http.post<import('../models/master-data.models').MaterialUomConversion[]>(
      `${this.baseUrl}/${materialId}/uom-conversions`,
      request,
    );
  }

  deleteUomConversion(materialId: number, conversionId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${materialId}/uom-conversions/${conversionId}`);
  }
}
