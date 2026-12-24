import { scrub } from '../scrub';

// The same cases as the server, which scrubs again.
it.each([
  ['no user ana.peña+1@x.co found', 'no user [email] found'],
  ['Authorization: Bearer abc.def-ghi', 'Authorization: Bearer [token]'],
  ['GET https://api.loqzen.com/api/x?pin=4321&q=ana failed', 'GET https://api.loqzen.com/api/x failed'],
  ['call +15550100123 now', 'call +[number] now'],
  ['PIN 4321 refused', 'PIN [number] refused'],
  ['at 40.712800,-74.006000', 'at [number],[number]'],
  ['Unexpected identifier "Ana Peña"', 'Unexpected identifier "[text]"'],
  ["Cannot read property 'name' of undefined", "Cannot read property 'name' of undefined"],
  ["no site 'Calle 8'", "no site '[text]'"],
  ['at punch (index.bundle:1234:56789)', 'at punch (index.bundle:1234:56789)'],
  ['at f (http://x/index.bundle?platform=ios:12:3456)', 'at f (http://x/index.bundle:12:3456)'],
  ['company 3f2504e0-4f89-11d3-9a0c-0305e82c3301', 'company [id]'],
])('%s', (raw, clean) => expect(scrub(raw)).toBe(clean));

it('takes a token out', () => {
  // Built here, so the file holds nothing that looks like a real token.
  const part = (text: string) => btoa(text).replace(/=+$/, '');
  const token = [part('{"alg":"HS256"}'), part('{"sub":"1"}'), part('made-up')].join('.');
  expect(scrub(`token ${token} expired`)).toBe('token [token] expired');
});
