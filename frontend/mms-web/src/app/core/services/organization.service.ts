import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateDepartmentRequest,
  CreateWarehouseBinRequest,
  CreateWarehouseRequest,
  Department,
  UpdateDepartmentRequest,
  UpdateWarehouseRequest,
  Warehouse,
  WarehouseBin,
} from '../models/master-data.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class OrganizationService {
  private readonly http = inject(HttpClient);

  searchDepartments(query: PagedQuery): Observable<PagedResult<Department>> {
    return this.http.get<PagedResult<Department>>(`${environment.apiBaseUrl}/departments`, {
      params: toHttpParams(query),
    });
  }

  createDepartment(request: CreateDepartmentRequest): Observable<Department> {
    return this.http.post<Department>(`${environment.apiBaseUrl}/departments`, request);
  }

  updateDepartment(id: number, request: UpdateDepartmentRequest): Observable<Department> {
    return this.http.put<Department>(`${environment.apiBaseUrl}/departments/${id}`, request);
  }

  searchWarehouses(query: PagedQuery): Observable<PagedResult<Warehouse>> {
    return this.http.get<PagedResult<Warehouse>>(`${environment.apiBaseUrl}/warehouses`, {
      params: toHttpParams(query),
    });
  }

  createWarehouse(request: CreateWarehouseRequest): Observable<Warehouse> {
    return this.http.post<Warehouse>(`${environment.apiBaseUrl}/warehouses`, request);
  }

  updateWarehouse(id: number, request: UpdateWarehouseRequest): Observable<Warehouse> {
    return this.http.put<Warehouse>(`${environment.apiBaseUrl}/warehouses/${id}`, request);
  }

  getBins(warehouseId: number): Observable<WarehouseBin[]> {
    return this.http.get<WarehouseBin[]>(
      `${environment.apiBaseUrl}/warehouses/${warehouseId}/bins`,
    );
  }

  createBin(warehouseId: number, request: CreateWarehouseBinRequest): Observable<WarehouseBin> {
    return this.http.post<WarehouseBin>(
      `${environment.apiBaseUrl}/warehouses/${warehouseId}/bins`,
      request,
    );
  }
}
