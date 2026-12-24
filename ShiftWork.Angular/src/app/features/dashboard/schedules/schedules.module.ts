import { DayTimePipe } from 'src/app/shared/times';
import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';

import { SchedulesRoutingModule } from './schedules-routing.module';
import { SchedulesComponent } from './schedules.component';
import { SharedModule } from '../../../shared/shared.module';


@NgModule({
  imports: [ DayTimePipe,
    CommonModule,
    SchedulesRoutingModule,
    SharedModule
  ]
})
export class SchedulesModule { }