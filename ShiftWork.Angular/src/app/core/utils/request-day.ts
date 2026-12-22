/** Time off is saved as days, at midnight UTC. Read as an instant, a day off in New York would start the evening before. */
export function requestDay(value: string | Date): Date {
  const date = new Date(value);
  if (date.getTime() % 86_400_000 !== 0) return new Date(date.getFullYear(), date.getMonth(), date.getDate());
  return new Date(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate());
}
