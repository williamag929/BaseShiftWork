// Fails when a build carries what must not reach the browser: the older sign-in, or a server by its number and without https.
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const FORBIDDEN = [/firebase/i, /firestore/i, /http:\/\/(?!127\.0\.0\.1)\d{1,3}(?:\.\d{1,3}){3}/];

export const problemsIn = (text) => FORBIDDEN.map((rule) => text.match(rule)?.[0]).filter(Boolean);

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const folder = process.argv[2];
  const files = readdirSync(folder, { recursive: true }).map(String).filter((f) => /\.(js|css|html)$/.test(f));
  const found = files.flatMap((f) => problemsIn(readFileSync(join(folder, f), 'utf8')).map((p) => `${f}: ${p}`));
  if (!files.length) found.push(`no files in ${folder}`);
  found.forEach((line) => console.error(line));
  console.log(`bundle guard: ${files.length} files, ${found.length} problems`);
  process.exit(found.length ? 1 : 0);
}
