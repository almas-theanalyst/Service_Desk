import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import type { Observable } from 'rxjs';

import type {
  BranchCalendar,
  SearchBranchesResponse,
  SetBranchCalendarRequest,
  SetBranchCalendarResponse,
} from './operational-hours.models';

@Injectable({ providedIn: 'root' })
export class OperationalHoursApi {
  private readonly http = inject(HttpClient);

  branches(): Observable<SearchBranchesResponse> {
    return this.http.get<SearchBranchesResponse>('/api/v1/organization/branches', {
      params: new HttpParams().set('isActive', true),
    });
  }

  calendar(branchId: number): Observable<BranchCalendar> {
    return this.http.get<BranchCalendar>(
      `/api/v1/service-level/branches/${branchId}/calendar`,
    );
  }

  save(
    branchId: number,
    request: SetBranchCalendarRequest,
  ): Observable<SetBranchCalendarResponse> {
    return this.http.put<SetBranchCalendarResponse>(
      `/api/v1/service-level/branches/${branchId}/calendar`,
      request,
    );
  }
}
