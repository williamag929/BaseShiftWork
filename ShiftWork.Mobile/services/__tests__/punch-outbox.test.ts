import { PunchOutbox, type NewPunch, type OutboxDeps, type PunchEntry } from '../punch-outbox.service';

const ME = { companyId: 'co', personId: 1 };

function world(over: Partial<OutboxDeps> = {}) {
  let now = Date.parse('2026-12-23T13:00:00Z');
  let ids = 0;
  const disk = { entries: [] as PunchEntry[] };
  const deps: OutboxDeps = {
    load: jest.fn(async () => JSON.parse(JSON.stringify(disk.entries))),
    save: jest.fn(async (entries) => { disk.entries = JSON.parse(JSON.stringify(entries)); }),
    who: jest.fn(async () => ME),
    uploadPhoto: jest.fn(async () => 'https://files/photo'),
    send: jest.fn(async (e: PunchEntry) => ({ eventLogId: e.eventLogId, eventType: e.eventType, eventDate: e.eventDate })),
    sendAnswers: jest.fn(async () => {}),
    onSent: jest.fn(async () => {}),
    discardPhoto: jest.fn(async () => {}),
    onRefused: jest.fn(async () => {}),
    now: () => now,
    newId: () => `id-${++ids}`,
    ...over,
  };
  return { deps, disk, outbox: new PunchOutbox(deps), pass: (ms: number) => { now += ms; } };
}

const punch = (over: Partial<NewPunch> = {}): NewPunch => ({
  ...ME, kind: 'button', eventType: 'clockin', eventDate: '2026-12-23T13:00:00.000Z', device: 'Pixel 8', locationId: 10, ...over,
});

const offline = { statusCode: 0 };
const send = (w: ReturnType<typeof world>) => w.deps.send as jest.Mock;

it('is on the phone before anything is sent, with the time of the tap', async () => {
  const w = world();
  send(w).mockRejectedValue(offline);
  await w.outbox.add(punch());
  expect(w.disk.entries).toMatchObject([{ eventLogId: 'id-1', eventDate: '2026-12-23T13:00:00.000Z', status: 'pending' }]);
  expect(w.deps.send).not.toHaveBeenCalled();
});

it('does not say it kept a punch it could not write down', async () => {
  const w = world({ save: jest.fn(async () => { throw new Error('full'); }) });
  await expect(w.outbox.add(punch())).rejects.toThrow();
  expect(w.outbox.getSnapshot()).toEqual([]);
});

it('keeps it without signal and sends it alone later, once, with the same id and time', async () => {
  const w = world();
  send(w).mockRejectedValueOnce(offline);
  const { eventLogId } = await w.outbox.add(punch());
  expect(await w.outbox.sendNow(eventLogId)).toEqual({ status: 'waiting', error: offline });
  w.pass(60_000);
  await w.outbox.drain();
  await w.outbox.drain();
  expect(w.deps.send).toHaveBeenCalledTimes(2);
  expect(send(w).mock.calls[1][0]).toMatchObject({ eventLogId: 'id-1', eventDate: '2026-12-23T13:00:00.000Z' });
  expect(w.disk.entries).toEqual([]);
  expect(w.deps.onSent).toHaveBeenCalledTimes(1);
});

it('is still there after the app is closed or the phone restarts', async () => {
  const w = world();
  send(w).mockRejectedValue(offline);
  const { eventLogId } = await w.outbox.add(punch());
  await w.outbox.sendNow(eventLogId);
  send(w).mockResolvedValue({ eventLogId, eventType: 'clockin', eventDate: '2026-12-23T13:00:00Z' });
  w.pass(3_600_000);
  const reopened = new PunchOutbox(w.deps);
  await reopened.drain();
  expect(send(w).mock.calls.at(-1)![0]).toMatchObject({ eventLogId, eventDate: '2026-12-23T13:00:00.000Z' });
  expect(w.disk.entries).toEqual([]);
});

it('sends in the order of the taps, and waits for the older one', async () => {
  const w = world();
  send(w).mockRejectedValue(offline);
  await w.outbox.add(punch());
  await w.outbox.add(punch({ eventType: 'clockout', eventDate: '2026-12-23T21:00:00.000Z' }));
  await w.outbox.drain();
  expect(w.deps.send).toHaveBeenCalledTimes(1);
  send(w).mockImplementation(async (e: PunchEntry) => ({ ...e }));
  w.pass(120_000);
  await w.outbox.drain();
  expect(send(w).mock.calls.slice(1).map((c) => c[0].eventType)).toEqual(['clockin', 'clockout']);
});

it('one tap asked twice at once is one request', async () => {
  const w = world();
  await w.outbox.add(punch());
  await Promise.all([w.outbox.drain(), w.outbox.drain()]);
  expect(w.deps.send).toHaveBeenCalledTimes(1);
});

it('the same tap reported twice within a minute is kept once', async () => {
  const w = world();
  send(w).mockRejectedValue(offline);
  const first = await w.outbox.add(punch({ kind: 'tag', tagKey: 'KEY' }));
  const again = await w.outbox.add(punch({ kind: 'tag', tagKey: 'KEY', eventType: 'clockout', eventDate: '2026-12-23T13:00:20.000Z' }));
  expect(again.eventLogId).toBe(first.eventLogId);
  expect(w.disk.entries).toHaveLength(1);
});

it.each([400, 403, 404, 409])('a punch the server refuses (%s) is kept and shown, and lets the next one through', async (statusCode) => {
  const w = world();
  send(w).mockRejectedValueOnce({ statusCode, code: 'punch_refused' });
  await w.outbox.add(punch());
  await w.outbox.add(punch({ eventType: 'clockout', eventDate: '2026-12-23T21:00:00.000Z' }));
  await w.outbox.drain();
  expect(w.disk.entries).toMatchObject([{ eventLogId: 'id-1', status: 'failed', errorCode: 'punch_refused' }]);
  await w.outbox.dismiss('id-1');
  expect(w.disk.entries).toEqual([]);
});

it.each([
  [{ statusCode: 401 }],
  [{ statusCode: 500 }],
  [{ statusCode: 429 }],
  [{ statusCode: 403, code: 'second_step_required' }],
  [{ statusCode: 403, code: 'other_person' }],
  // A server that doesn't know the route yet.
  [{ statusCode: 404 }],
])('%p is not a refusal: the punch waits', async (error) => {
  const w = world();
  send(w).mockRejectedValue(error);
  await w.outbox.add(punch());
  await w.outbox.drain();
  expect(w.disk.entries).toMatchObject([{ status: 'pending' }]);
});

it('never sends one person’s punch with another person’s session, and does not let it block', async () => {
  const w = world();
  await w.outbox.add(punch({ personId: 2 }));
  await w.outbox.add(punch());
  await w.outbox.drain();
  expect(send(w).mock.calls.map((c) => c[0].personId)).toEqual([1]);
  expect(w.disk.entries).toMatchObject([{ personId: 2, status: 'pending' }]);
});

it('sends nothing while nobody is signed in', async () => {
  const w = world({ who: jest.fn(async () => null) });
  await w.outbox.add(punch());
  await w.outbox.drain();
  expect(w.deps.send).not.toHaveBeenCalled();
});

it('the photo goes first; without signal it is not given up', async () => {
  const w = world({ uploadPhoto: jest.fn(async () => { throw new Error('Failed to upload photo: Network request failed'); }) });
  await w.outbox.add(punch({ photoUri: 'file://p.jpg' }));
  for (let i = 0; i < 8; i++) { await w.outbox.drain(); w.pass(120_000); }
  expect(w.deps.send).not.toHaveBeenCalled();
  (w.deps.uploadPhoto as jest.Mock).mockResolvedValue('https://files/photo');
  await w.outbox.drain();
  expect(send(w).mock.calls[0][0]).toMatchObject({ photoUrl: 'https://files/photo' });
  expect(w.deps.discardPhoto).toHaveBeenCalledWith('file://p.jpg');
});

it('a photo the server will not take does not hold the time record', async () => {
  const w = world({ uploadPhoto: jest.fn(async () => { throw new Error('Failed to upload photo: Upload failed: 413 - too big'); }) });
  await w.outbox.add(punch({ photoUri: 'file://p.jpg' }));
  for (let i = 0; i < 6; i++) { await w.outbox.drain(); w.pass(120_000); }
  expect(w.disk.entries).toEqual([]);
  expect(send(w).mock.calls[0][0].photoUrl).toBeUndefined();
});

it('answers go after their punch, without sending the punch again', async () => {
  const w = world({ sendAnswers: jest.fn().mockRejectedValueOnce(offline).mockResolvedValue(undefined) });
  await w.outbox.add(punch({ answers: [{ kioskQuestionId: 3, answerText: 'yes' }] }));
  await w.outbox.drain();
  w.pass(120_000);
  await w.outbox.drain();
  expect(w.deps.send).toHaveBeenCalledTimes(1);
  expect(w.deps.sendAnswers).toHaveBeenLastCalledWith('id-1', [{ kioskQuestionId: 3, answerText: 'yes' }]);
  expect(w.disk.entries).toEqual([]);
});

it('in, out and in again within a minute without signal are three punches', async () => {
  const w = world();
  send(w).mockRejectedValue(offline);
  await w.outbox.add(punch());
  await w.outbox.add(punch({ eventType: 'clockout', eventDate: '2026-12-23T13:00:20.000Z' }));
  await w.outbox.add(punch({ eventDate: '2026-12-23T13:00:40.000Z' }));
  expect(w.disk.entries).toHaveLength(3);
});

const noNetwork = () => jest.fn(async () => { throw new Error('Failed to upload photo: Network request failed'); });

it('a photo that never uploads does not hold the punch and the ones behind it for ever', async () => {
  const w = world({ uploadPhoto: noNetwork() });
  await w.outbox.add(punch({ photoUri: 'punch-x.jpg' }));
  await w.outbox.add(punch({ eventType: 'clockout', eventDate: '2026-12-23T21:00:00.000Z' }));
  for (let i = 0; i < 500; i++) { await w.outbox.drain(); w.pass(120_000); }
  expect(send(w).mock.calls.map((c) => c[0].eventLogId)).toEqual(['id-1', 'id-2']);
  expect(w.disk.entries).toEqual([]);
});

it('without signal for a day, the photo still goes with its punch', async () => {
  const w = world({ uploadPhoto: noNetwork() });
  send(w).mockRejectedValue(offline);
  await w.outbox.add(punch({ photoUri: 'punch-x.jpg' }));
  for (let i = 0; i < 200; i++) { await w.outbox.drain(); w.pass(600_000); }
  (w.deps.uploadPhoto as jest.Mock).mockResolvedValue('https://files/photo');
  send(w).mockResolvedValue({ eventLogId: 'id-1', eventType: 'clockin', eventDate: '2026-12-23T13:00:00Z' });
  w.pass(120_000);
  await w.outbox.drain();
  expect(send(w).mock.calls.at(-1)![0]).toMatchObject({ photoUrl: 'https://files/photo' });
});

it('a photo file that is gone does not delay the punch at all', async () => {
  const w = world({ findPhoto: jest.fn(async () => null) });
  await w.outbox.add(punch({ photoUri: 'punch-gone.jpg' }));
  await w.outbox.drain();
  expect(w.deps.uploadPhoto).not.toHaveBeenCalled();
  expect(send(w)).toHaveBeenCalledTimes(1);
});

it('uploads from where the photo is now, not from where it was', async () => {
  const w = world({ findPhoto: jest.fn(async (name: string) => `file:///new-container/${name}`) });
  await w.outbox.add(punch({ photoUri: 'punch-x.jpg' }));
  await w.outbox.drain();
  expect(w.deps.uploadPhoto).toHaveBeenCalledWith('file:///new-container/punch-x.jpg');
});

it.each([503, 401, 408, 429])('a %s from the photo store does not cost the photo', async (status) => {
  const w = world({ uploadPhoto: jest.fn(async () => { throw new Error(`Failed to upload photo: Upload failed: ${status} - busy`); }) });
  await w.outbox.add(punch({ photoUri: 'punch-x.jpg' }));
  for (let i = 0; i < 6; i++) { await w.outbox.drain(); w.pass(120_000); }
  expect(w.deps.discardPhoto).not.toHaveBeenCalled();
  expect(send(w)).not.toHaveBeenCalled();
});

it.each([400, 403, 404, 409])('a %s without a known reason (a proxy, a permission) means wait', async (statusCode) => {
  const w = world();
  send(w).mockRejectedValue({ statusCode });
  await w.outbox.add(punch());
  await w.outbox.drain();
  expect(w.disk.entries).toMatchObject([{ status: 'pending' }]);
});

it.each(['NFC_REQUIRED', 'TAG_NOT_FOUND', 'SITE_NOT_FOUND', 'EVENT_DATE_INVALID', 'ALREADY_ON_SHIFT', 'NOT_ON_SHIFT'])('%s is final: the office has it', async (code) => {
  const w = world();
  send(w).mockRejectedValue({ statusCode: 409, code });
  await w.outbox.add(punch());
  await w.outbox.drain();
  expect(w.disk.entries).toMatchObject([{ status: 'failed', errorCode: code }]);
});

const failingFirst = (w: ReturnType<typeof world>, statusCode: number) => send(w).mockImplementation(async (e: PunchEntry) => {
  if (e.eventLogId === 'id-1') throw { statusCode };
  return { eventLogId: e.eventLogId, eventType: e.eventType, eventDate: e.eventDate };
});
const rounds = async (w: ReturnType<typeof world>, n = 12, every = 120_000) => { for (let i = 0; i < n; i++) { await w.outbox.drain(); w.pass(every); } };
const out = () => punch({ eventType: 'clockout', eventDate: '2026-12-23T21:00:00.000Z' });

it('a punch the server keeps turning down lets the later ones go, and stays', async () => {
  const w = world();
  failingFirst(w, 403);
  await w.outbox.add(punch());
  await w.outbox.add(out());
  await rounds(w);
  expect(w.disk.entries).toMatchObject([{ eventLogId: 'id-1', status: 'pending' }]);
});

it('a server that is failing holds the order', async () => {
  const w = world();
  failingFirst(w, 500);
  await w.outbox.add(punch());
  await w.outbox.add(out());
  await rounds(w);
  expect(w.disk.entries).toHaveLength(2);
  expect(w.disk.entries[0].failures).toBeGreaterThanOrEqual(5);
});

it('a tag tap never passes an older punch still waiting', async () => {
  const w = world();
  failingFirst(w, 403);
  await w.outbox.add(punch());
  await w.outbox.add({ ...out(), kind: 'tag', tagKey: 'K' });
  await rounds(w);
  expect(w.disk.entries).toHaveLength(2);
});

it('starts counting again after being without signal', async () => {
  const w = world();
  send(w).mockRejectedValue({ statusCode: 403 });
  await w.outbox.add(punch());
  await rounds(w, 4);
  send(w).mockRejectedValue(offline);
  await rounds(w, 1);
  expect(w.disk.entries[0]).toMatchObject({ refusals: 0, failures: 0 });
});

it('without a connection the photo loses no patience', async () => {
  const w = world({ uploadPhoto: noNetwork(), online: jest.fn(async () => false) });
  await w.outbox.add(punch({ photoUri: 'punch-x.jpg' }));
  await rounds(w, 50);
  expect(w.deps.send).not.toHaveBeenCalled();
  expect(w.disk.entries[0].photoFailures ?? 0).toBe(0);
});

it('hours without signal do not use up the patience for the photo', async () => {
  const up = noNetwork();
  const w = world({ uploadPhoto: up });
  send(w).mockRejectedValue(offline);
  await w.outbox.add(punch({ photoUri: 'punch-a.jpg' }));
  await rounds(w, 8, 1_200_000);
  up.mockImplementationOnce(async () => { throw new Error('Failed to upload photo: Upload failed: 503 - busy'); });
  send(w).mockImplementation(async (e: PunchEntry) => ({ ...e }));
  await w.outbox.drain();
  expect(w.deps.discardPhoto).not.toHaveBeenCalled();
});

it('does not look at who is signed in when nothing waits', async () => {
  const w = world();
  await w.outbox.drain();
  expect(w.deps.who).not.toHaveBeenCalled();
});

const ANSWERS = [{ kioskQuestionId: 3, answerText: 'Yes' }];

it('takes answers given after a tap, while the punch still waits', async () => {
  const w = world();
  send(w).mockRejectedValueOnce(offline);
  const entry = await w.outbox.add(punch({ kind: 'tag', tagKey: 't', eventType: 'clockout' }));
  await w.outbox.sendNow(entry.eventLogId);
  await w.outbox.answer(entry, ANSWERS);
  w.pass(60_000);
  await w.outbox.drain();
  expect(w.deps.sendAnswers).toHaveBeenCalledWith('id-1', ANSWERS);
  expect(w.disk.entries).toEqual([]);
});

it('keeps answers given after the punch went, until they arrive', async () => {
  const w = world({ sendAnswers: jest.fn().mockRejectedValueOnce(offline).mockResolvedValue(undefined) });
  const entry = await w.outbox.add(punch({ eventType: 'clockout' }));
  await w.outbox.sendNow(entry.eventLogId);
  await w.outbox.answer(entry, ANSWERS, 'server-id');
  expect(w.disk.entries).toMatchObject([{ sentAs: 'server-id', answers: ANSWERS }]);
  w.pass(60_000);
  await w.outbox.drain();
  expect(w.deps.sendAnswers).toHaveBeenLastCalledWith('server-id', ANSWERS);
  expect(w.disk.entries).toEqual([]);
  expect(w.deps.send).toHaveBeenCalledTimes(1);
});

it('does not lose answers given while the punch is on its way', async () => {
  let arrive!: () => void;
  const w = world();
  send(w).mockImplementation((e: PunchEntry) => new Promise((resolve) => { arrive = () => resolve({ eventLogId: e.eventLogId, eventType: e.eventType, eventDate: e.eventDate }); }));
  const entry = await w.outbox.add(punch({ eventType: 'clockout' }));
  const sending = w.outbox.drain();
  await new Promise((r) => setTimeout(r, 0));
  const answering = w.outbox.answer(entry, ANSWERS);
  await new Promise((r) => setTimeout(r, 0));
  arrive();
  await Promise.all([sending, answering]);
  expect(w.deps.sendAnswers).toHaveBeenCalledWith('id-1', ANSWERS);
  expect(w.disk.entries).toEqual([]);
});

const TWO = [{ kioskQuestionId: 1, answerText: 'No' }, { kioskQuestionId: 2, answerText: 'all good' }];
const gone = { statusCode: 404 };
const sentAnswers = (w: ReturnType<typeof world>) => w.deps.sendAnswers as jest.Mock;

it.each([['without signal', offline], ['refused for good', { statusCode: 403, code: 'punch_refused' }]])(
  'keeps the answers given while the punch was on its way and it failed %s', async (_name, error) => {
    const w = world();
    let fail!: () => void;
    send(w).mockImplementation(async () => { throw error; });
    send(w).mockImplementationOnce(() => new Promise((_resolve, reject) => { fail = () => reject(error); }));
    const entry = await w.outbox.add(punch({ kind: 'tag', tagKey: 'KEY', eventType: 'clockout' }));
    const draining = w.outbox.drain();
    while (!fail) await new Promise((r) => setTimeout(r, 0));
    const answering = w.outbox.answer(entry, TWO);
    await new Promise((r) => setTimeout(r, 0));
    fail();
    await Promise.all([draining, answering]);
    expect(w.disk.entries[0].answers).toEqual(TWO);
  });

const refusal = { statusCode: 403, code: 'punch_refused' };
const refusedInFlight = async (afterwards: object) => {
  let fail!: () => void;
  const w = world();
  send(w).mockImplementation(async () => { throw afterwards; });
  send(w).mockImplementationOnce(() => new Promise((_resolve, reject) => { fail = () => reject(refusal); }));
  const entry = await w.outbox.add(punch({ kind: 'tag', tagKey: 'KEY', eventType: 'clockout' }));
  const now = w.outbox.sendNow(entry.eventLogId);
  while (!fail) await new Promise((r) => setTimeout(r, 0));
  const answering = w.outbox.answer(entry, TWO);
  await new Promise((r) => setTimeout(r, 0));
  fail();
  const [outcome] = await Promise.all([now, answering]);
  return { w, outcome };
};

it('sends once more to the office the answers given while a punch it then refused was on its way', async () => {
  const { w, outcome } = await refusedInFlight(refusal);
  expect(send(w)).toHaveBeenCalledTimes(2);
  expect(send(w).mock.calls[1][0]).toMatchObject({ eventLogId: 'id-1', answers: TWO });
  expect(w.disk.entries).toMatchObject([{ status: 'failed', errorCode: 'punch_refused', answers: TWO }]);
  expect(w.deps.onRefused).toHaveBeenCalledTimes(1);
  expect(outcome.status).toBe('refused');
});

it('keeps trying if the signal is lost before the office has those answers', async () => {
  const { w, outcome } = await refusedInFlight(offline);
  expect(w.disk.entries).toMatchObject([{ status: 'pending', errorCode: 'punch_refused', answers: TWO }]);
  expect(outcome.status).toBe('refused');
});

it('keeps the answers given while the screens were being told the punch went', async () => {
  let tell!: () => void;
  const w = world({ onSent: jest.fn(() => new Promise<void>((resolve) => { tell = resolve; })) });
  const entry = await w.outbox.add(punch({ kind: 'tag', tagKey: 'KEY' }));
  const draining = w.outbox.drain();
  while (!tell) await new Promise((r) => setTimeout(r, 0));
  const answering = w.outbox.answer(entry, TWO);
  await new Promise((r) => setTimeout(r, 0));
  tell();
  await Promise.all([draining, answering]);
  expect(sentAnswers(w)).toHaveBeenCalledWith('id-1', TWO);
});

it('one question deleted meanwhile does not lose the other answers', async () => {
  const w = world();
  const kept: number[] = [];
  sentAnswers(w).mockImplementation(async (_id: string, answers: typeof TWO) => {
    if (answers.some((a) => a.kioskQuestionId === 1)) throw gone;
    kept.push(...answers.map((a) => a.kioskQuestionId));
  });
  await w.outbox.add(punch({ answers: TWO }));
  await w.outbox.drain();
  expect(kept).toEqual([2]);
  expect(w.disk.entries).toEqual([]);
});

it('a signal lost while sending them one by one leaves them to be sent again', async () => {
  const w = world();
  sentAnswers(w).mockRejectedValueOnce(gone).mockRejectedValueOnce(offline);
  await w.outbox.add(punch({ answers: TWO }));
  await w.outbox.drain();
  expect(w.disk.entries).toMatchObject([{ sentAs: 'id-1', answers: TWO }]);
});

it('answers for a punch the server matched to an earlier one go to that one', async () => {
  const w = world();
  send(w).mockResolvedValue({ eventLogId: 'earlier', eventType: 'clockout', eventDate: '2026-12-23T13:00:00Z' });
  const entry = await w.outbox.add(punch({ kind: 'tag', tagKey: 'KEY', eventType: 'clockout' }));
  await w.outbox.drain();
  await w.outbox.answer(entry, TWO);
  expect(sentAnswers(w)).toHaveBeenCalledWith('earlier', TWO);
});

it('answers given after the punch was held go to the office with it, and it stays held', async () => {
  const w = world();
  send(w).mockRejectedValueOnce({ statusCode: 400, code: 'EVENT_DATE_INVALID' })
    .mockRejectedValueOnce(offline)
    .mockRejectedValue({ statusCode: 403, code: 'punch_refused' });
  const entry = await w.outbox.add(punch({ kind: 'tag', tagKey: 'KEY' }));
  await w.outbox.drain();
  await w.outbox.answer(entry, TWO);
  w.pass(120_000);
  await w.outbox.drain();
  expect(send(w).mock.calls.at(-1)![0]).toMatchObject({ eventLogId: 'id-1', answers: TWO });
  expect(w.disk.entries).toMatchObject([{ status: 'failed', errorCode: 'EVENT_DATE_INVALID', answers: TWO }]);
  expect(sentAnswers(w)).not.toHaveBeenCalled();
});
