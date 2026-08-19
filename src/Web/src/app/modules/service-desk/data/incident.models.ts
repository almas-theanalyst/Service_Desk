export interface BranchRow {
  readonly id: number;
  readonly branchCode: string;
  readonly branchName: string;
}

export interface BranchSearchResponse {
  readonly rows: readonly BranchRow[];
}

export interface EmployeeRow {
  readonly id: number;
  readonly employeeCode: string;
  readonly fullName: string;
  readonly phone: string | null;
  readonly branchName: string | null;
}

export interface EmployeeSearchResponse {
  readonly rows: readonly EmployeeRow[];
  readonly totalCount: number;
}

export interface AssetRow {
  readonly id: number;
  readonly assetNumber: string;
  readonly assetName: string;
  readonly serialNumber: string | null;
}

export interface AssetSearchResponse {
  readonly rows: readonly AssetRow[];
  readonly totalCount: number;
}

export interface RaiseIncidentRequest {
  readonly requestKind: 'AssetIssue';
  readonly subject: string;
  readonly description: string;
  readonly priority: 'Low' | 'Medium' | 'High';
  readonly requestCategoryId: null;
  readonly requestSubCategoryId: null;
  readonly serviceTemplateId: null;
  readonly assetId: number | null;
  readonly manualAssetText: string | null;
  readonly requestedByEmployeeId: number;
  readonly onBehalfOfEmployeeId: number;
  readonly branchId: number;
  readonly newService: null;
}

export interface RaiseIncidentResponse {
  readonly id: number;
  readonly requestNumber: string;
  readonly requestKind: string;
  readonly status: string;
}

export interface AttachmentMetadataRequest {
  readonly attachmentType: 'Requester';
  readonly filePath: string;
  readonly fileName: string;
  readonly contentType: string;
  readonly sizeBytes: number;
}
