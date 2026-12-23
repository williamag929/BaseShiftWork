export type TabletRefusal = 'key_refused' | 'not_activated';
export type AdminAccess = 'ok' | 'wrong' | 'not_set' | 'too_many' | 'no_connection' | 'failed' | TabletRefusal;

type ApiError = { response?: { status?: number; data?: { code?: string } } };

/** Whether the server turned the tablet itself away, as opposed to failing. */
export function tabletRefusal(err: unknown): TabletRefusal | null {
  const code = (err as ApiError | null)?.response?.data?.code;
  if (code === 'kiosk_key_refused') return 'key_refused';
  return code === 'kiosk_activation_required' || code === 'kiosk_admin_needs_activation' ? 'not_activated' : null;
}

/** What the server said when the tablet asked to open its admin menu. */
export async function openAdmin(
  send: () => Promise<{ verified: boolean; reason?: string | null }>,
): Promise<AdminAccess> {
  try {
    const { verified, reason } = await send();
    if (verified) return 'ok';
    return reason === 'not_set' ? 'not_set' : 'wrong';
  } catch (err) {
    const response = (err as ApiError)?.response;
    if (!response) return 'no_connection';
    if (response.status === 429) return 'too_many';
    return tabletRefusal(err) ?? 'failed';
  }
}
