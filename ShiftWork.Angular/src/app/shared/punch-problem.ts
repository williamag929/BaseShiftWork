/** What to tell the person when the server does not take a punch or an entry, in the page's language. */
export function punchProblem(error: unknown, fallback: string): string {
  const answer = error as { status?: number; error?: { code?: string } } | undefined;
  switch (answer?.error?.code) {
    case 'other_person': return $localize`:@@punch.other_person:You can only record your own times.`;
    case 'punch_refused': return $localize`:@@punch.refused:It was not accepted. The office has it.`;
    case 'NFC_REQUIRED': return $localize`:@@punch.nfc_required:This site requires tapping its NFC tag to clock in or out.`;
    case 'EVENT_DATE_INVALID': return $localize`:@@punch.time_invalid:Its time is not accepted. The office has it.`;
    case 'punch_try_later': return $localize`:@@punch.try_later:Too many at once. Wait a minute and try again.`;
  }
  return answer?.status === 409
    ? $localize`:@@punch.conflict:That is already recorded, or does not match the current status.`
    : fallback;
}
