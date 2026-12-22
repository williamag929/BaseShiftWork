import assert from 'node:assert/strict';
import { test } from 'node:test';
import { problemsIn } from './bundle-guard.mjs';

test('finds the older sign-in and servers by their number', () => {
  assert.equal(problemsIn('x="Firebase"').length, 1);
  assert.equal(problemsIn('cloud.firestore').length, 1);
  assert.deepEqual(problemsIn('a="http://203.0.113.7:5182/api"'), ['http://203.0.113.7']);
});

test('lets our addresses through', () => {
  assert.deepEqual(problemsIn('"/api" "https://mcp.loqzen.com" "http://www.w3.org/2000/svg" "10.0.0.1"'), []);
});
