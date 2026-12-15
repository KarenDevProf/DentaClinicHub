import { describe, expect, it } from 'vitest';
import { visibleNavItems } from './navigation';

describe('visibleNavItems', () => {
  it('shows only sections the user has permissions for, in menu order', () => {
    const items = visibleNavItems(['Audit.Read', 'Appointments.Read', 'Patients.Create']);
    expect(items.map((i) => i.key)).toEqual(['calendar', 'audit']);
  });

  it('shows nothing without permissions', () => {
    expect(visibleNavItems(undefined)).toEqual([]);
    expect(visibleNavItems([])).toEqual([]);
  });
});
