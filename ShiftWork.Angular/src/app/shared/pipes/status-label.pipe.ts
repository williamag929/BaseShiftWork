import { Pipe, PipeTransform } from '@angular/core';

/** The API stores statuses and types as English codes; this is what people read instead. */
const LABELS = new Map<string, string>(Object.entries({
  active: $localize`:@@common.active:Active`,
  inactive: $localize`:@@common.inactive:Inactive`,
  all: $localize`:@@status.all:All`,
  pending: $localize`:@@status.pending:Pending`,
  approved: $localize`:@@status.approved:Approved`,
  denied: $localize`:@@status.denied:Denied`,
  cancelled: $localize`:@@status.cancelled:Cancelled`,
  draft: $localize`:@@status.draft:Draft`,
  published: $localize`:@@status.published:Published`,
  unpublished: $localize`:@@status.unpublished:Unpublished`,
  archived: $localize`:@@status.archived:Archived`,
  submitted: $localize`:@@status.submitted:Submitted`,
  void: $localize`:@@status.void:Void`,
  open: $localize`:@@status.open:Open`,
  accepted: $localize`:@@status.accepted:Accepted`,
  completed: $localize`:@@status.completed:Completed`,
  missed: $localize`:@@status.missed:Missed`,
  sandbox: $localize`:@@status.sandbox:Sandbox`,
  success: $localize`:@@status.success:Success`,
  pushed: $localize`:@@status.pushed:Sent`,
  failed: $localize`:@@status.failed:Failed`,
  skipped: $localize`:@@status.skipped:Skipped`,
  expired: $localize`:@@status.expired:Expired`,
  expiringsoon: $localize`:@@status.expiring_soon:Expiring soon`,
  valid: $localize`:@@status.valid:Valid`,

  vacation: $localize`:@@type.vacation:Vacation`,
  sick: $localize`:@@type.sick:Sick leave`,
  pto: $localize`:@@type.pto:PTO`,
  personal: $localize`:@@type.personal:Personal day`,
  unpaid: $localize`:@@type.unpaid:Unpaid leave`,

  general: $localize`:@@type.general:General`,
  safety: $localize`:@@type.safety:Safety`,
  hr: $localize`:@@type.hr:HR`,
  operations: $localize`:@@type.operations:Operations`,
  alert: $localize`:@@type.alert:Alert`,
  policy: $localize`:@@type.policy:Policy`,
  low: $localize`:@@priority.low:Low`,
  normal: $localize`:@@priority.normal:Normal`,
  high: $localize`:@@priority.high:High`,
  urgent: $localize`:@@priority.urgent:Urgent`,
  critical: $localize`:@@priority.critical:Critical`,

  toolboxtalk: $localize`:@@type.toolbox_talk:Toolbox talk`,
  safetydatasheet: $localize`:@@type.safety_data_sheet:Safety data sheet`,
  orientation: $localize`:@@type.orientation:Orientation`,
  instructionalvideo: $localize`:@@type.instructional_video:Instructional video`,
  training: $localize`:@@type.training:Training`,
  manual: $localize`:@@type.manual:Manual`,
  procedure: $localize`:@@type.procedure:Procedure`,
  productinfo: $localize`:@@type.product_info:Product information`,
  floorplan: $localize`:@@type.floor_plan:Floor plan`,
  other: $localize`:@@type.other:Other`,

  public: $localize`:@@access.public:Everyone`,
  locationonly: $localize`:@@access.location_only:This location only`,
  restricted: $localize`:@@access.restricted:Restricted`,
}));

@Pipe({ name: 'statusLabel', standalone: true })
export class StatusLabelPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return value ? LABELS.get(value.toLowerCase()) ?? value : '';
  }
}
