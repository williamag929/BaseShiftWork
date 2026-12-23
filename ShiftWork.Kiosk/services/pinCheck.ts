export type PinCheck = 'ok' | 'wrong' | 'unchecked' | 'too_many' | 'failed' | 'no_key';

/**
 * Asks the server whether the PIN is right. With no server to ask, the punch may go on if it can be sealed:
 * the server checks it when it arrives.
 * Without the key to seal it, the server would refuse the punch later, so it must not be recorded ('no_key').
 */
export async function checkPin(
  verify: () => Promise<boolean>,
  ensureKey: () => Promise<boolean>,
): Promise<PinCheck> {
  const canSeal = await ensureKey();
  try {
    if (!(await verify())) return 'wrong';
    return canSeal ? 'ok' : 'no_key';
  } catch (err) {
    const response = (err as { response?: { status?: number; data?: { code?: string } } })?.response;
    if (response?.status === 429) return 'too_many';
    const unreachable = !response ||
      ((response.status ?? 0) >= 500 && response.data?.code !== 'kiosk_activation_required');
    if (!unreachable) return 'failed';
    return canSeal ? 'unchecked' : 'no_key';
  }
}
