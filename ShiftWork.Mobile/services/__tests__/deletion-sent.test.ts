// The shared mock keeps nothing; this one does.
jest.mock('@react-native-async-storage/async-storage', () => {
  const kept = new Map<string, string>();
  return {
    __esModule: true,
    default: {
      getItem: jest.fn(async (k: string) => kept.get(k) ?? null),
      setItem: jest.fn(async (k: string, v: string) => { kept.set(k, v); }),
      removeItem: jest.fn(async (k: string) => { kept.delete(k); }),
      getAllKeys: jest.fn(async () => [...kept.keys()]),
      multiRemove: jest.fn(async (keys: string[]) => { keys.forEach((k) => kept.delete(k)); }),
      clear: jest.fn(async () => { kept.clear(); }),
    },
  };
});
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
