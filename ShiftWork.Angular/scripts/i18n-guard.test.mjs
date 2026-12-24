import { test } from 'node:test';
import assert from 'node:assert/strict';
import { findViolations, run } from './i18n-guard.mjs';

const count = (code) => findViolations('a.ts', code).length;

test('flags a literal in a toast', () => {
  assert.equal(count(`this.toastr.success('Saved');`), 1);
  assert.equal(count('this.toastr.error(`Failed for ${name}`);'), 1);
  assert.equal(count(`this.toastr.error(err.message || 'Failed');`), 1);
  assert.equal(count(`this.toastr.success(ok ? 'Saved' : other);`), 1);
  assert.equal(count(`this.toastr.success('a' + name + ' added');`), 1);
});

test('flags the title and the button label too', () => {
  assert.equal(count('this.toastr.error(message, "Webcam Error");'), 1);
  assert.equal(count("this.snackBar.open($localize`Saved`, 'Close');"), 1);
});

test('flags literal words of the in-app dialog', () => {
  assert.equal(count("this.confirms.ask({ message: 'Delete?', confirm: $localize`Delete` });"), 1);
  assert.equal(count("this.confirms.ask({ message: $localize`Delete?`, confirm: 'Delete' });"), 1);
});

test('flags browser windows', () => {
  assert.equal(count(`alert(message);`), 1);
  assert.equal(count(`if (window.confirm($localize\`Sure?\`)) go();`), 1);
  assert.equal(count(`const a = prompt(q);`), 1);
});

test('takes $localize, variables, calls and a component own method named confirm', () => {
  assert.equal(count('this.toastr.success($localize`:@@a:Saved for ${name}:name:.`);'), 0);
  assert.equal(count(`this.toastr.error(this.reason(err, fallback));`), 0);
  assert.equal(count(`this.confirm(); this.second.confirm(code);`), 0);
  assert.equal(count("this.toastr.error(lines.join('\\n'), undefined, { timeOut: 10000 });"), 0);
});

test('the app has no literal in a toast or dialog, and no browser window', () => {
  assert.deepEqual(run().map((v) => `${v.path}:${v.line} ${v.text}`), []);
});

test('flags a time written by hand', () => {
  const clock = (file, code) => findViolations(file, code).length;
  assert.equal(clock('a.html', "{{ at | date:'shortTime' }}"), 1);
  assert.equal(clock('a.html', "{{ at | date: 'short' : 'UTC' }}"), 1);
  assert.equal(clock('a.html', "{{ at | date:'medium' }}"), 1);
  assert.equal(clock('a.html', "{{ at | date:'EEE, HH:mm' }}"), 1);
  assert.equal(clock('a.ts', "formatDate(at, 'short', locale)"), 1);
  assert.equal(clock('a.ts', 'at.toLocaleTimeString()'), 1);
  assert.equal(clock('a.html', "{{ at | lzTime }} {{ day | date:'mediumDate' }} {{ at | date:'EEE d MMM, h:mm a' }}"), 0);
});
