import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import type { Observable } from 'rxjs';

import type {
  AssetSearchResponse,
  AttachmentMetadataRequest,
  BranchSearchResponse,
  EmployeeSearchResponse,
  RaiseIncidentRequest,
  RaiseIncidentResponse,
} from './incident.models';

@Injectable({ providedIn: 'root' })
export class IncidentApi {
  private readonly http = inject(HttpClient);

  branches(): Observable<BranchSearchResponse> {
    return this.http.get<BranchSearchResponse>('/api/v1/organization/branches', {
      params: new HttpParams().set('isActive', true),
    });
  }

  employees(branchId: number): Observable<EmployeeSearchResponse> {
    return this.http.get<EmployeeSearchResponse>('/api/v1/organization/employees', {
      params: new HttpParams()
        .set('branchId', branchId)
        .set('isActive', true)
        .set('skip', 0)
        .set('take', 200),
    });
  }

  assets(branchId: number, employeeId: number): Observable<AssetSearchResponse> {
    return this.http.get<AssetSearchResponse>('/api/v1/assets', {
      params: new HttpParams()
        .set('branchId', branchId)
        .set('employeeId', employeeId)
        .set('isBulk', false)
        .set('includeDeleted', false)
        .set('skip', 0)
        .set('take', 200),
    });
  }

  raise(request: RaiseIncidentRequest): Observable<RaiseIncidentResponse> {
    return this.http.post<RaiseIncidentResponse>('/api/v1/service-desk/requests', request);
  }

  addAttachment(requestId: number, request: AttachmentMetadataRequest): Observable<unknown> {
    return this.http.post(`/api/v1/service-desk/requests/${requestId}/attachments`, request);
  }
}
