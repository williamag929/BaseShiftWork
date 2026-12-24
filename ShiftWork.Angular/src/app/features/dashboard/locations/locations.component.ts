import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import '@angular/localize/init';
import '@angular/localize/init';
import { Component, OnInit, ViewChild, ElementRef, NgZone, inject } from '@angular/core';
import { FormBuilder, FormGroup, ValidatorFn, Validators } from '@angular/forms';
import { Location } from 'src/app/core/models/location.model';
import { LocationRefusedError, LocationService } from 'src/app/core/services/location.service';
import { AuthService } from 'src/app/core/services/auth.service';
import { GoogleMap, MapCircle } from '@angular/google-maps';
import { ToastrService } from 'ngx-toastr';
import { MapMarker } from "@angular/google-maps";
import { Observable } from 'rxjs';
import { Store } from '@ngrx/store';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { TIMEZONES } from 'src/app/core/data/timezones';
import { themeColor } from 'src/app/core/services/theme.service';
import { Timezone } from 'src/app/core/models/timezone.model';

const isBlank = (value: unknown): boolean => value === null || value === undefined || value === '';

/** A site may have no point, but half of one is a mistake. */
const halfPoint: ValidatorFn = (form) =>
  isBlank(form.get('latitude')?.value) === isBlank(form.get('longitude')?.value) ? null : { halfPoint: true };

@Component({
  selector: 'app-locations',
  templateUrl: './locations.component.html',
  styleUrls: ['./locations.component.css'],
  standalone: false
})
export class LocationsComponent implements OnInit {
  private readonly confirms = inject(ConfirmService);
  @ViewChild(GoogleMap, { static: false }) map!: GoogleMap;
  @ViewChild(MapCircle, { static: false }) circle!: MapCircle;
  // @ViewChild('addressSearch', { static: true }) addressSearch!: ElementRef;
  @ViewChild('addressSearch') addressSearch!: ElementRef;
  showMapModal: boolean = false;
  private autocomplete?: google.maps.places.Autocomplete;

  ngAfterViewInit(): void {
    // Don't initialize autocomplete here anymore
    // It will be initialized when modal opens
  }

  timezones: Timezone[] = TIMEZONES;

  activeCompany$: Observable<any>;
  activeCompany: any;
  locations: Location[] = [];
  locationForm!: FormGroup;
  selectedLocation: Location | null = null;
  mapOptions!: google.maps.MapOptions;
  markerOptions: google.maps.MarkerOptions = { draggable: true };
  markerPosition?: google.maps.LatLngLiteral;
  circleOptions: google.maps.CircleOptions = {
    draggable: false,
    strokeColor: themeColor('link'),
    strokeOpacity: 0.8,
    strokeWeight: 2,
    fillColor: themeColor('link'),
    fillOpacity: 0.25,
  };
  loading = false;
  error: any = null;

  constructor(
    private locationService: LocationService,
    private authService: AuthService,
    private fb: FormBuilder,
    private toastr: ToastrService,
    private store: Store<AppState>,
    private ngZone: NgZone,
    public permissions: PermissionService
  ) {
    this.activeCompany$ = this.store.select(selectActiveCompany);
  }

  ngOnInit(): void {
    this.activeCompany$.subscribe((company: { companyId: string }) => {
      if (company) {
        this.activeCompany = company;
        this.loading = true;
        this.locationService.getLocations(company.companyId).subscribe(locations => {
          this.locations = locations;
          this.loading = false;
        },
          (error: any) => {
            this.error = error;
            this.loading = false;
          }
        );
      }
    });

    this.locationForm = this.fb.group({
      name: ['', Validators.required],
      address: ['', Validators.required],
      city: [''],
      state: [''],
      country: [''],
      zipCode: [''],
      latitude: [null],
      longitude: [null],
      ratioMax: [100, Validators.required],
      timezone: [''],
      email: ['', [Validators.email]],
      phoneNumber: [''],
      externalCode: [''],
      status: ['Active', Validators.required],
      requirePin: [true],
      requirePhoto: [true],
      requireNfc: [false],
    }, { validators: halfPoint });

    this.mapOptions = {
      center: { lat: 36.1699, lng: -115.1398 }, // Default to Las Vegas
      zoom: 12
    };

    this.setCurrentLocation();

    const userTimezone = Intl.DateTimeFormat().resolvedOptions().timeZone;
    const timezoneExists = this.timezones.some(tz => tz.value === userTimezone);

    if (timezoneExists) {
      this.locationForm.get('timezone')?.setValue(userTimezone);
    }
  }

  cancelEdit(): void {
    this.selectedLocation = null;
    this.nfcBusy = false;
    this.locationForm.reset({
      name: '',
      address: '',
      city: '',
      state: '',
      country: '',
      zipCode: '',
      latitude: null,
      longitude: null,
      ratioMax: 100,
      timezone: '',
      email: '',
      phoneNumber: '',
      externalCode: '',
      status: 'Active',
      requirePin: true,
      requirePhoto: true,
      requireNfc: false,
    });

    const userTimezone = Intl.DateTimeFormat().resolvedOptions().timeZone;
    if (this.timezones.some(tz => tz.value === userTimezone)) {
      this.locationForm.get('timezone')?.setValue(userTimezone);
    }
    this.setCurrentLocation();
  }

  get hasPoint(): boolean {
    const { latitude, longitude } = this.locationForm.value;
    return !isBlank(latitude) && !isBlank(longitude);
  }

  onMapClick(event: google.maps.MapMouseEvent): void {
    if (event.latLng) {
      this.markerPosition = event.latLng.toJSON();
      this.locationForm.patchValue({
        latitude: this.markerPosition.lat,
        longitude: this.markerPosition.lng
      });
    }
  }

  saveLocation(): void {
    if (!this.locationForm.valid) {
      return;
    }

    const formValue = this.locationForm.value;
    const locationData = {
      ...formValue,
      geoCoordinates: isBlank(formValue.latitude) ? null : {
        latitude: formValue.latitude,
        longitude: formValue.longitude,
      },
      floor: '',
      region: '',
      street: '',
      building: '',
      department: '',
    };
    delete locationData.latitude;
    delete locationData.longitude;

    if (this.selectedLocation) {
      const updatedLocation: Location = {
        ...this.selectedLocation,
        ...locationData
      };
      this.locationService.updateLocation(this.activeCompany.companyId, updatedLocation.locationId, updatedLocation).subscribe(
        (result) => {
          const index = this.locations.findIndex(l => l.locationId === result.locationId);
          if (index > -1) {
            this.locations[index] = result;
          }
          this.toastr.success($localize`:@@locations.saved:Location saved.`);
          this.cancelEdit();
        },
        err => this.saveFailed(err, $localize`:@@locations.save_failed:The location wasn't saved. Try again.`)
      );
    } else {
      const newLocation = { ...locationData, companyId: this.activeCompany.companyId } as Location;
      this.locationService.createLocation(this.activeCompany.companyId, newLocation).subscribe({
        next: (location: Location) => {
          this.locations.push(location);
          this.toastr.success($localize`:@@locations.created:Location created.`);
          this.cancelEdit();
        },
        error: err => this.saveFailed(err, $localize`:@@locations.create_failed:The location wasn't created. Try again.`)
      });
    }
  }

  private saveFailed(err: unknown, otherwise: string): void {
    const reasons: Record<string, () => string> = {
      location_name_taken: () => $localize`:@@locations.name_taken:There is already an active site with that name.`,
      location_radius_invalid: () => $localize`:@@locations.radius_invalid:The radius must be between 30 and 5000 meters.`,
      location_timezone_invalid: () => $localize`:@@locations.timezone_invalid:That time zone is not known.`,
    };
    const reason = err instanceof LocationRefusedError ? reasons[err.code] : undefined;
    this.toastr.error(reason ? reason() : otherwise);
  }

  readonly nfcTagUrlBase = 'https://t.loqzen.com/t/';
  nfcBusy = false;

  nfcTagUrl(location: Location | null): string | null {
    return location?.nfcTagKey ? this.nfcTagUrlBase + location.nfcTagKey : null;
  }

  copyNfcTagUrl(url: string): void {
    navigator.clipboard.writeText(url).then(
      () => this.toastr.success($localize`:@@locations.nfc_copied:Tag link copied.`),
      () => this.toastr.error($localize`:@@locations.nfc_copy_failed:Could not copy. Select the link and copy it.`),
    );
  }

  regenerateNfcTag(): void {
    const current = this.selectedLocation;
    if (!current || this.nfcBusy) {
      return;
    }
    if (!current.nfcTagKey) {
      this.writeNfcTag(current);
      return;
    }
    this.confirms.ask({
      message: $localize`:@@locations.nfc_regenerate_confirm:Create a new tag link? The current tag stops working right away and must be written again.`,
      confirm: $localize`:@@locations.nfc_regenerate_yes:Create new link`,
      danger: true,
    }).subscribe((yes) => {
      if (yes) this.writeNfcTag(current);
    });
  }

  private writeNfcTag(current: Location): void {
    this.nfcBusy = true;
    // With no tag on screen, only create a missing one: this page may be older than a tag already written.
    const request = current.nfcTagKey
      ? this.locationService.regenerateNfcTag(this.activeCompany.companyId, current.locationId)
      : this.locationService.ensureNfcTag(this.activeCompany.companyId, current.locationId);
    request.subscribe({
      next: (updated) => {
        const merged = { ...current, nfcTagKey: updated.nfcTagKey, nfcLastTappedAt: updated.nfcLastTappedAt };
        // The user may have switched site or cancelled while this was in flight; don't overwrite that form.
        if (this.selectedLocation?.locationId === current.locationId) {
          this.selectedLocation = merged;
        }
        const index = this.locations.findIndex(l => l.locationId === merged.locationId);
        if (index > -1) {
          this.locations[index] = { ...this.locations[index], nfcTagKey: merged.nfcTagKey, nfcLastTappedAt: merged.nfcLastTappedAt };
        }
        this.toastr.success($localize`:@@locations.nfc_regenerated:New tag link ready. Write it to the tag.`);
        this.nfcBusy = false;
      },
      error: () => {
        this.toastr.error($localize`:@@locations.nfc_regenerate_failed:Could not create the tag link.`);
        this.nfcBusy = false;
      },
    });
  }

  private setCurrentLocation(): void {
    if (!this.selectedLocation) {
      this.markerPosition = undefined;
    }

    if (navigator.geolocation) {
      navigator.geolocation.getCurrentPosition(
        (position) => {
          const { latitude, longitude } = position.coords;
          this.mapOptions = { ...this.mapOptions, center: { lat: latitude, lng: longitude } };

          if (!this.selectedLocation) {
            this.markerPosition = { lat: latitude, lng: longitude };
            this.locationForm.patchValue({ latitude, longitude });
          }
        },
        () => this.toastr.info($localize`:@@locations.no_current:Your location couldn't be read. The map starts at its usual place.`)
      );
    }
  }



  // Add these methods to your component class


  openMapModal(): void {
    this.showMapModal = true;
    // Prevent body scroll when modal is open
    setTimeout(() => {
      this.initializeAutocomplete();
    }, 100);

    document.body.style.overflow = 'hidden';
  }

  private initializeAutocomplete(): void {
    if (!this.addressSearch?.nativeElement) {
      return;
    }

    // Clean up existing autocomplete if any
    if (this.autocomplete) {
      google.maps.event.clearInstanceListeners(this.autocomplete);
    }

    this.autocomplete = new google.maps.places.Autocomplete(
      this.addressSearch.nativeElement
    );

    this.autocomplete.addListener('place_changed', () => {
      this.ngZone.run(() => {
        const place: google.maps.places.PlaceResult = this.autocomplete!.getPlace();
        if (place.geometry && place.geometry.location) {
          const location = place.geometry.location;
          this.mapOptions = {
            ...this.mapOptions,
            center: location.toJSON()
          };
          this.markerPosition = location.toJSON();
          this.locationForm.patchValue({
            latitude: this.markerPosition.lat,
            longitude: this.markerPosition.lng,
            address: place.formatted_address
          });
          if (this.map) {
            this.map.panTo(location.toJSON());
          }
        }
      });
    });
  }

  closeMapModal(): void {
    this.showMapModal = false;

    // Clean up autocomplete listeners
    if (this.autocomplete) {
      google.maps.event.clearInstanceListeners(this.autocomplete);
    }
    // Restore body scroll
    document.body.style.overflow = 'auto';
  }

  confirmMapSelection(): void {
    // The coordinates are already set in the form via onMapClick
    // Just close the modal
    this.closeMapModal();

    // Optional: Show a success message
    console.log('Location selected:', {
      lat: this.locationForm.get('latitude')?.value,
      lng: this.locationForm.get('longitude')?.value,
      radius: this.locationForm.get('ratioMax')?.value
    });
  }

  editLocation(location: Location): void {
    this.selectedLocation = location;
    this.nfcBusy = false;
    this.locationForm.patchValue({
      ...location,
      latitude: location.geoCoordinates?.latitude,
      longitude: location.geoCoordinates?.longitude,
      requirePin: location.requirePin ?? true,
      requirePhoto: location.requirePhoto ?? true,
      requireNfc: location.requireNfc ?? false
    });

    if (location.geoCoordinates) {
      this.markerPosition = {
        lat: location.geoCoordinates.latitude,
        lng: location.geoCoordinates.longitude
      };
      this.mapOptions = {
        ...this.mapOptions,
        center: this.markerPosition
      };
      if (this.map) {
        this.map.panTo(this.markerPosition);
      }
    } else {
      this.markerPosition = undefined;
    }
  }

  // Make sure to clean up on component destroy
  ngOnDestroy(): void {
    // Restore body scroll if modal was open
    document.body.style.overflow = 'auto';
  }

}