export interface Role {
    roleId: number;
    name: string;
    description?: string;
    permissions: string[]; // Array of permission strings
    status: string; // e.g., active, inactive
    companyId: string;
    /** Sent by a screen that shows "every site", so that leaving it out is meant. */
    knowsAllSites?: boolean;
    /** The screen offered answering shift offers as a choice, so leaving it out is meant. */
    knowsShiftOffers?: boolean;    
 }