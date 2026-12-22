type Group = 'status' | 'event' | 'time_off_type' | 'bulletin_type' | 'priority' | 'safety_type' | 'document_type' | 'access';

/** The server names states and types in English; this gives the word a person reads. */
export function labelOf(t: (key: string) => string, group: Group, value?: string | null): string {
  if (!value) return '';
  const key = `labels.${group}.${value.toLowerCase().replace(/[^a-z]/g, '')}`;
  const label = t(key);
  return label === key ? value : label;
}
