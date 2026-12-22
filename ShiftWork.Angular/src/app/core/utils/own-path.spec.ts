import { ownPath } from './own-path';

describe('ownPath', () => {
  for (const path of ['/dashboard', '/dashboard/people?tab=2', '/account/second-step?next=%2Fdashboard', '/kiosk'])
    it(`goes back to ${path}`, () => expect(ownPath(path)).toBe(path));

  for (const path of [null, '', 'dashboard', '//evil.com', '/\\evil.com', 'https://evil.com', 'javascript:alert(1)', '/a\nb', '/auth/sign-in?next=/x', '/auth'])
    it(`ignores ${JSON.stringify(path)}`, () => expect(ownPath(path)).toBeNull());
});
