/**
 * Sections of the Business app. A section is shown when the caller has its permission in the current clinic
 * (TenantResponse.myPermissions). This only hides menu items; the API enforces every permission itself.
 */
export interface NavItem {
  key: 'calendar' | 'patients' | 'finance' | 'reports' | 'staff' | 'settings' | 'audit';
  path: string;
  permission: string;
  /** ROADMAP phase that builds the screen; undefined when the screen already works. */
  phase?: number;
}

export const navItems: readonly NavItem[] = [
  { key: 'calendar', path: 'calendar', permission: 'Appointments.Read', phase: 3 },
  { key: 'patients', path: 'patients', permission: 'Patients.Read', phase: 3 },
  { key: 'finance', path: 'finance', permission: 'Finance.Read', phase: 5 },
  { key: 'reports', path: 'reports', permission: 'Reports.Read', phase: 5 },
  { key: 'staff', path: 'staff', permission: 'Employees.Read' },
  { key: 'settings', path: 'settings', permission: 'Settings.Manage', phase: 2 },
  { key: 'audit', path: 'audit', permission: 'Audit.Read' },
];

export function visibleNavItems(permissions: readonly string[] | undefined): NavItem[] {
  const granted = new Set(permissions ?? []);
  return navItems.filter((item) => granted.has(item.permission));
}

export function findNavItem(key: NavItem['key']): NavItem {
  const item = navItems.find((i) => i.key === key);
  if (!item) {
    throw new Error(`Unknown section ${key}`);
  }
  return item;
}
