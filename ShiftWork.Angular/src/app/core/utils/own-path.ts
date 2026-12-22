/** A page of ours to go back to after signing in. Anything else, an address of another site included, is ignored. */
export function ownPath(next: string | null | undefined): string | null {
  return next && /^\/(?![/\\]|auth(?:[/?#]|$))[\w\-/.?=&%~:,+]*$/.test(next) ? next : null;
}
