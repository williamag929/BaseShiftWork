import { createAction, props } from '@ngrx/store';
import { Company } from '../../core/models/company.model';

export const loadCompanies = createAction('[Company] Load Companies');
export const loadCompaniesSuccess = createAction('[Company] Load Companies Success', props<{ companies: Company[] }>());
export const loadCompaniesFailure = createAction('[Company] Load Companies Failure', props<{ error: any }>());
/** Nothing of the person who leaves stays for the next one. */
export const forgetCompanies = createAction('[Company] Forget Companies');
export const setActiveCompany = createAction('[Company] Set Active Company', props<{ company: Company }>());