import { Alert, type AlertButton } from 'react-native';
import { startOver } from '../startOver';

const t = (key: string) => key;

describe('startOver', () => {
  const alert = jest.spyOn(Alert, 'alert').mockImplementation(() => undefined);
  const run = async (pendingCount: number) => {
    const queue = { getSnapshot: () => ({ pendingCount }), discardUnsent: jest.fn(async () => undefined) };
    const reset = jest.fn(async () => undefined);
    await startOver(queue, reset, t);
    return { queue, reset };
  };
  beforeEach(() => alert.mockClear());

  it('starts over at once when nothing is waiting', async () => {
    const { reset } = await run(0);
    expect(reset).toHaveBeenCalled();
    expect(alert).not.toHaveBeenCalled();
  });

  it('asks first when told to, also with nothing waiting', async () => {
    const queue = { getSnapshot: () => ({ pendingCount: 0 }), discardUnsent: jest.fn(async () => undefined) };
    const reset = jest.fn(async () => undefined);

    await startOver(queue, reset, t, { always: true });
    expect(reset).not.toHaveBeenCalled();

    await (alert.mock.calls[0][2] as AlertButton[]).find((b) => b.style === 'destructive')!.onPress!();
    expect(reset).toHaveBeenCalled();
  });

  it('does nothing when the screen has locked before the person confirms', async () => {
    const queue = { getSnapshot: () => ({ pendingCount: 2 }), discardUnsent: jest.fn(async () => undefined) };
    const reset = jest.fn(async () => undefined);

    await startOver(queue, reset, t, { always: true, allowed: () => false });
    await (alert.mock.calls[0][2] as AlertButton[]).find((b) => b.style === 'destructive')!.onPress!();

    expect(queue.discardUnsent).not.toHaveBeenCalled();
    expect(reset).not.toHaveBeenCalled();
  });

  it('does nothing with unsent punches until the person confirms they will be lost', async () => {
    const { queue, reset } = await run(2);
    expect(reset).not.toHaveBeenCalled();
    expect(queue.discardUnsent).not.toHaveBeenCalled();

    const confirm = (alert.mock.calls[0][2] as AlertButton[]).find((b) => b.style === 'destructive')!;
    await confirm.onPress!();
    expect(queue.discardUnsent).toHaveBeenCalled();
    expect(reset).toHaveBeenCalled();
  });
});
