/** What a role limited to some sites may hold and the server still refuses to it. */
export const NEEDS_EVERY_SITE = new Set([
  'analytics.view', 'audit-history.read', 'areas.create', 'areas.update', 'areas.delete',
  'bulletins.create', 'bulletins.delete', 'bulletins.track-reads', 'company-settings.update', 'companies.billing',
  'company-users.read', 'company-users.update', 'company-users.roles.update', 'company-users.profile.update',
  'costcodes.create', 'costcodes.update', 'costcodes.delete', 'credentials.create', 'credentials.update', 'credentials.delete',
  'crews.create', 'crews.update', 'crews.delete', 'crews.assign', 'documents.upload', 'documents.delete', 'documents.archive', 'documents.manage',
  'kiosk.devices.manage', 'kiosk.questions.manage', 'locations.create', 'locations.update', 'locations.delete',
  'people.create', 'people.update', 'people.delete', 'permissions.read', 'person-crews.update',
  'procore.read', 'procore.manage', 'procore.sync', 'pto.update',
  'roles.read', 'roles.create', 'roles.update', 'roles.delete', 'roles.permissions.update',
  'safety.create', 'safety.delete', 'safety.track', 'tasks.create', 'tasks.update', 'tasks.delete',
]);
