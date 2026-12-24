import { clearDeletionSent, deletionSent, markDeletionSent } from '../deletion-sent';

const mine = [{ companyId: 'A', personId: 3 }];

it('is remembered until it is taken back', async () => {
  await markDeletionSent(mine);
  expect(await deletionSent()).toEqual(mine);
  await clearDeletionSent();
  expect(await deletionSent()).toBeNull();
});

it('a session that still works a while later shows the account is still there', async () => {
  const now = jest.spyOn(Date, 'now').mockReturnValue(1_000_000);
  await markDeletionSent(mine);
  await clearDeletionSent({ olderThanMs: 120_000 });
  expect(await deletionSent()).toEqual(mine);
  now.mockReturnValue(1_000_000 + 121_000);
  await clearDeletionSent({ olderThanMs: 120_000 });
  expect(await deletionSent()).toBeNull();
  now.mockRestore();
});
