const OURS = ['admin', 'employee', 'supervisor', 'manager', 'foreman'];

/** The roles Loqzen names are said in the person's language; a company's own names stay as written. */
export const roleName = (t: (key: string) => string, name: string) => {
  const key = name.trim().toLowerCase();
  return OURS.includes(key) ? t(`role_names.${key}`) : name;
};
