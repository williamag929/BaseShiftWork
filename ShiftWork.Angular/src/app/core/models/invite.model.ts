export interface SendInviteRequest {
  roleIds: number[];
}

export interface InviteStatusResponse {
  hasAppAccess: boolean;
  status: 'None' | 'Pending' | 'Active';
  companyUser?: any;
  profiles: any[];
}

export interface SendInviteResponse {
  expiresAt: Date;
  pendingUser: any;
}
