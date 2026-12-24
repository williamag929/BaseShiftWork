import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import ts from 'typescript';

const TOAST_METHODS = new Set(['success', 'error', 'warning', 'info', 'open', 'show']);
const TOASTS = /(toast|toastr|snackbar)\w*$/i;
const BROWSER_WINDOWS = new Set(['alert', 'confirm', 'prompt']);
const DIALOG_WORDS = new Set(['message', 'confirm', 'cancel', 'title']);

/** A literal with words in it, anywhere the value can come from. A call's arguments are its own business. */
function hasLiteral(node) {
  if (!node) return false;
  if (ts.isStringLiteralLike(node)) return /[A-Za-z]{2,}/.test(node.text);
  if (ts.isTemplateExpression(node)) {
    return [node.head, ...node.templateSpans.map((s) => s.literal)].some((p) => /[A-Za-z]{2,}/.test(p.text))
      || node.templateSpans.some((s) => hasLiteral(s.expression));
  }
  if (ts.isParenthesizedExpression(node)) return hasLiteral(node.expression);
  if (ts.isConditionalExpression(node)) return hasLiteral(node.whenTrue) || hasLiteral(node.whenFalse);
  if (ts.isBinaryExpression(node)) return hasLiteral(node.left) || hasLiteral(node.right);
  return false;
}

/** Times are written by the shared 12-hour helpers, not by the locale's presets (24 hours in Spanish) or by hand. */
const CLOCKS = [/date\s*:\s*'(short|shortTime|medium|mediumTime)'/, /date\s*:\s*'[^']*HH:mm/, /formatDate\([^)]*,\s*'(short|shortTime|medium|mediumTime)'/, /toLocaleTimeString\(|\b(date|time|when)\w*\.toLocaleString\(/i];

function findClocks(filePath, content) {
  return content.split('\n').flatMap((text, i) => (!text.includes('// clock:csv') && CLOCKS.some((c) => c.test(text)) ? [{ path: filePath, line: i + 1, text: text.trim() }] : []));
}

export function findViolations(filePath, content) {
  if (filePath.endsWith('.html')) return findClocks(filePath, content);
  const source = ts.createSourceFile(filePath, content, ts.ScriptTarget.Latest, true);
  const out = [];
  const add = (node) => out.push({
    path: filePath,
    line: source.getLineAndCharacterOfPosition(node.getStart()).line + 1,
    text: node.getText().split('\n')[0],
  });

  const visit = (node) => {
    if (ts.isCallExpression(node)) {
      const callee = node.expression;
      if (ts.isIdentifier(callee) && BROWSER_WINDOWS.has(callee.text)) add(node);
      if (ts.isPropertyAccessExpression(callee)) {
        const owner = callee.expression.getText();
        const method = callee.name.text;
        if (owner === 'window' && BROWSER_WINDOWS.has(method)) add(node);
        if (TOAST_METHODS.has(method) && TOASTS.test(owner) && node.arguments.slice(0, 2).some(hasLiteral)) add(node);
        const [request] = node.arguments;
        if (method === 'ask' && /confirms$/i.test(owner) && request && ts.isObjectLiteralExpression(request)
          && request.properties.some((p) => ts.isPropertyAssignment(p) && DIALOG_WORDS.has(p.name.getText()) && hasLiteral(p.initializer))) {
          add(node);
        }
      }
    }
    ts.forEachChild(node, visit);
  };
  visit(source);
  return out.concat(findClocks(filePath, content));
}

export function run(root = fileURLToPath(new URL('../src/app', import.meta.url))) {
  return fs.readdirSync(root, { recursive: true })
    .filter((f) => (f.endsWith('.ts') || f.endsWith('.html')) && !f.endsWith('.spec.ts'))
    .flatMap((f) => findViolations(f, fs.readFileSync(path.join(root, f), 'utf8')));
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const found = run();
  for (const v of found) console.error(`${v.path}:${v.line} ${v.text}`);
  if (found.length) {
    console.error(`${found.length} text(s) without $localize in a toast or dialog, browser window(s) or time(s) not written by the shared helpers.`);
    process.exit(1);
  }
}
