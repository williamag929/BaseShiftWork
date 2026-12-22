import { createReducer, on } from '@ngrx/store';
import { initialCompanyState } from './company.state';
import { loadCompanies, loadCompaniesSuccess, loadCompaniesFailure, setActiveCompany, forgetCompanies } from './company.actions';

export const companyReducer = createReducer(
  initialCompanyState,
  on(loadCompanies, state => ({
    ...state,
    companies: [], // The stored list may be of somebody who used this browser before.
    loading: true,
    error: null
  })),
  on(loadCompaniesSuccess, (state, { companies }) => ({
    ...state,
    companies: companies,
    loading: false
  })),
  on(loadCompaniesFailure, (state, { error }) => ({
    ...state,
    loading: false,
    error: error
  })),
  on(forgetCompanies, () => initialCompanyState),
  on(setActiveCompany, (state, { company }) => ({
    ...state,
    activeCompany: company
  }))
);