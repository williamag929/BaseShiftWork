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

it('a punch the server keeps failing on lets the later ones go, and stays', async () => {
  const w = world();
  send(w).mockImplementation(async (e: PunchEntry) => {
    if (e.eventLogId === 'id-1') throw { statusCode: 500 };
    return { eventLogId: e.eventLogId, eventType: e.eventType, eventDate: e.eventDate };
  });
  await w.outbox.add(punch());
  await w.outbox.add(punch({ eventType: 'clockout', eventDate: '2026-12-23T21:00:00.000Z' }));
  for (let i = 0; i < 12; i++) { await w.outbox.drain(); w.pass(120_000); }
  expect(w.disk.entries).toMatchObject([{ eventLogId: 'id-1', status: 'pending' }]);
});

it('does not look at who is signed in when nothing waits', async () => {
  const w = world();
  await w.outbox.drain();
  expect(w.deps.who).not.toHaveBeenCalled();
});
