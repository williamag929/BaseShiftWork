export interface SendInviteRequest {
  roleIds: number[];
}

export interface CompleteInviteRequest {
  inviteToken: string;
  personId: number;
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
