import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import type { Observable } from 'rxjs';

import type { HolidayRow, SaveHolidayRequest, SearchBranchesResponse, SearchHolidaysResponse } from './holidays.models';

@Injectable({ providedIn: 'root' })
export class HolidaysApi {
  private readonly http = inject(HttpClient);

  branches(): Observable<SearchBranchesResponse> {
    return this.http.get<SearchBranchesResponse>('/api/v1/organization/branches', {
      params: new HttpParams().set('isActive', true),
    });
  }

  search(year: number, branchId: number | null): Observable<SearchHolidaysResponse> {
    let params = new HttpParams().set('year', year).set('activeOnly', true);
    if (branchId !== null) params = params.set('branchId', branchId);
    return this.http.get<SearchHolidaysResponse>('/api/v1/service-level/holidays', { params });
  }

  create(request: SaveHolidayRequest): Observable<{ readonly id: number }> {
    return this.http.post<{ readonly id: number }>('/api/v1/service-level/holidays', request);
  }

  update(row: HolidayRow, request: SaveHolidayRequest, isActive = true): Observable<unknown> {
    return this.http.put(`/api/v1/service-level/holidays/${row.id}`, { ...request, isActive });
  }

  setBranches(id: number, branchIds: readonly number[]): Observable<unknown> {
    return this.http.put(`/api/v1/service-level/holidays/${id}/branches`, { branchIds });
  }
}

