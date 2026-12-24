import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { problemLines, serverProblem } from './server-problem';

const refused = (codes?: string) => new HttpErrorResponse({
  status: 409,
  error: 'English for developers',
  headers: new HttpHeaders(codes ? { 'X-Problem-Codes': codes } : {}),
});

describe('serverProblem', () => {
  it('says each code in the page language', () => {
    expect(serverProblem(refused('overlap,min_rest:8'), 'x'))
      .toBe('This shift overlaps another one.\nThere must be at least 8 hours between shifts.');
  });

  it('never shows the server text: without codes it says the fallback', () => {
    expect(serverProblem(refused(), 'Not saved.')).toBe('Not saved.');
    expect(serverProblem(refused('something_new'), 'Not saved.')).toBe('Not saved.');
    expect(serverProblem(refused('?'), 'Not saved.')).toBe('Not saved.');
  });

  it('keeps what it knows when one code is not known', () => {
    expect(serverProblem(refused('already_covered,?'), 'x')).toBe('Somebody already covers this shift.');
  });

  it('gives a warning it cannot name a general line', () => {
    expect(problemLines(refused('max_weekly:40'), ['a', 'b']))
      .toBe('It goes over 40 hours in the week.\nIt goes against a company rule.');
  });

  it('writes the limit the way the page writes numbers', () => {
    expect(serverProblem(refused('max_weekly:40.00'), 'x')).toBe('It goes over 40 hours in the week.');
    expect(serverProblem(refused('max_daily:7.50'), 'x')).toBe('It goes over 7.5 hours in the day.');
  });
});
