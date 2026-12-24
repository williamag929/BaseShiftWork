/** The audit trail stores entity and action names as English codes; this is what people read instead. */
const ENTITIES: Record<string, string> = {
  person: $localize`:@@audit.entity_person:Person`,
  schedule: $localize`:@@audit.entity_schedule:Schedule`,
  scheduleshift: $localize`:@@audit.entity_shift:Shift`,
  location: $localize`:@@audit.entity_location:Location`,
  area: $localize`:@@audit.entity_area:Area`,
  shiftevent: $localize`:@@audit.entity_punch:Clock-in or clock-out`,
  task: $localize`:@@audit.entity_task:Task`,
  taskshift: $localize`:@@audit.entity_task_shift:Task on a shift`,
  company: $localize`:@@audit.entity_company:Company`,
  role: $localize`:@@audit.entity_role:Role`,
};

const ACTIONS: Record<string, string> = {
  created: $localize`:@@audit.created:Created`,
  updated: $localize`:@@audit.updated:Updated`,
  deleted: $localize`:@@audit.deleted:Deleted`,
};

export const auditEntityLabel = (name: string): string => ENTITIES[name?.toLowerCase()] ?? name;

export const auditActionLabel = (action: string): string => ACTIONS[action?.toLowerCase()] ?? action;
