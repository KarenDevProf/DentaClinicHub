import { DateTime, Settings } from 'luxon';
import { luxonLocalizer } from 'react-big-calendar';

const localizer = luxonLocalizer(DateTime, { firstDayOfWeek: 1 });

/**
 * react-big-calendar draws with luxon. Making the clinic's zone luxon's default shows the grid in the clinic's clock
 * whatever the computer's zone is (the dates stay real instants). Only the calendar uses luxon.
 */
export function clinicLocalizer(zone: string) {
  if (Settings.defaultZone.name !== zone) {
    Settings.defaultZone = zone;
  }
  return localizer;
}

export function resetClinicClock() {
  Settings.defaultZone = 'system';
}
