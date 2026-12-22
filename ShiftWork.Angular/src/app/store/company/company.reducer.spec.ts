import { forgetCompanies, loadCompanies } from './company.actions';
import { companyReducer } from './company.reducer';
import { initialCompanyState } from './company.state';

describe('companyReducer', () => {
  const stored = { ...initialCompanyState, companies: [{ companyId: 'OLD' } as any], activeCompany: { companyId: 'OLD' } as any };

  it('forgets everything of the person who leaves', () => expect(companyReducer(stored, forgetCompanies())).toEqual(initialCompanyState));
  it('never offers the stored list while the real one loads', () => expect(companyReducer(stored, loadCompanies()).companies).toEqual([]));
});
