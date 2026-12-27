import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateRoleRequest,
  CreateUserRequest,
  PermissionItem,
  ResetUserPasswordRequest,
  RoleMaster,
  UpdateRoleRequest,
  UpdateUserRequest,
  UserAdmin,
} from '../models/master-data.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class UsersService {
  private readonly http = inject(HttpClient);
  private readonly usersUrl = `${environment.apiBaseUrl}/users`;
  private readonly rolesUrl = `${environment.apiBaseUrl}/roles`;

  /** Lọc theo từng cột, thay cho một ô tìm kiếm gộp. */
  searchUsers(
    query: PagedQuery & {
      userName?: string | null;
      fullName?: string | null;
      contact?: string | null;
      department?: string | null;
      jobTitle?: string | null;
    },
  ): Observable<PagedResult<UserAdmin>> {
    return this.http.get<PagedResult<UserAdmin>>(this.usersUrl, { params: toHttpParams(query) });
  }

  getUser(id: number): Observable<UserAdmin> {
    return this.http.get<UserAdmin>(`${this.usersUrl}/${id}`);
  }

  createUser(request: CreateUserRequest): Observable<UserAdmin> {
    return this.http.post<UserAdmin>(this.usersUrl, request);
  }

  updateUser(id: number, request: UpdateUserRequest): Observable<UserAdmin> {
    return this.http.put<UserAdmin>(`${this.usersUrl}/${id}`, request);
  }

  setUserActive(id: number, active: boolean): Observable<void> {
    return this.http.post<void>(`${this.usersUrl}/${id}/${active ? 'activate' : 'deactivate'}`, {});
  }

  resetPassword(id: number, request: ResetUserPasswordRequest): Observable<void> {
    return this.http.post<void>(`${this.usersUrl}/${id}/reset-password`, request);
  }

  listRoles(): Observable<RoleMaster[]> {
    return this.http.get<RoleMaster[]>(this.rolesUrl);
  }

  listPermissions(): Observable<PermissionItem[]> {
    return this.http.get<PermissionItem[]>(`${this.rolesUrl}/permissions`);
  }

  createRole(request: CreateRoleRequest): Observable<RoleMaster> {
    return this.http.post<RoleMaster>(this.rolesUrl, request);
  }

  updateRole(id: number, request: UpdateRoleRequest): Observable<RoleMaster> {
    return this.http.put<RoleMaster>(`${this.rolesUrl}/${id}`, request);
  }
}
