export type PinCheck = 'ok' | 'wrong' | 'unchecked' | 'too_many' | 'failed';

/**
 * Asks the server whether the PIN is right. With no server to ask, the punch may go on if it can be sealed:
 * the server checks it when it arrives.
 */
export async function checkPin(verify: () => Promise<boolean>, canSeal: boolean): Promise<PinCheck> {
  try {
    return (await verify()) ? 'ok' : 'wrong';
  } catch (err) {
    const response = (err as { response?: { status?: number; data?: { code?: string } } })?.response;
    if (response?.status === 429) return 'too_many';
    const unreachable = !response ||
      ((response.status ?? 0) >= 500 && response.data?.code !== 'kiosk_activation_required');
    return unreachable && canSeal ? 'unchecked' : 'failed';
  }
}
