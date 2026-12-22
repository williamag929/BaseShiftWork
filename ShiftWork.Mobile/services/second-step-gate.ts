import { router } from 'expo-router';

let showing = false;

/** The server refuses everything of a company to an Admin without second step. Many requests fail at once: one screen. */
export function askSecondStep(): void {
  if (showing) return;
  showing = true;
  router.push('/account/second-step?required=1' as any);
}

export const secondStepClosed = (): void => { showing = false; };
