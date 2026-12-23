export type AdminAccess = 'ok' | 'wrong' | 'not_set' | 'too_many' | 'not_activated' | 'no_connection' | 'failed';

/** What the server said when the tablet asked to open its admin menu. */
export async function openAdmin(
  send: () => Promise<{ verified: boolean; reason?: string | null }>,
): Promise<AdminAccess> {
  try {
    const { verified, reason } = await send();
    if (verified) return 'ok';
    return reason === 'not_set' ? 'not_set' : 'wrong';
  } catch (err) {
    const response = (err as { response?: { status?: number; data?: { code?: string } } })?.response;
    if (!response) return 'no_connection';
    if (response.status === 429) return 'too_many';
    return response.data?.code === 'kiosk_admin_needs_activation' ? 'not_activated' : 'failed';
  }
}
