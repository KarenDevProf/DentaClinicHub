import type { RouteObject } from 'react-router';
import { BranchEditPage } from '../features/clinic/BranchEditPage';
import { BranchesPage } from '../features/clinic/BranchesPage';
import { ClinicDetailsPage } from '../features/clinic/ClinicDetailsPage';
import { ClinicLayout } from '../features/clinic/ClinicLayout';
import { ClosureDaysPage } from '../features/clinic/ClosureDaysPage';
import { AuditPage } from '../pages/AuditPage';
import { NotFoundPage } from '../pages/NotFoundPage';
import { Section } from '../pages/Section';
import { StaffPage } from '../pages/StaffPage';
import { TenantHome } from '../pages/TenantHome';
import { TenantSelectPage } from '../pages/TenantSelectPage';
import { TenantLayout } from './TenantLayout';

/** Every clinic screen lives under /t/:tenantId, mirroring /api/v1/tenants/{tenantId} on the server. */
export const routes: RouteObject[] = [
  { path: '/', element: <TenantSelectPage /> },
  {
    path: '/t/:tenantId',
    element: <TenantLayout />,
    children: [
      { index: true, element: <TenantHome /> },
      { path: 'calendar', element: <Section section="calendar" /> },
      { path: 'patients', element: <Section section="patients" /> },
      { path: 'finance', element: <Section section="finance" /> },
      { path: 'reports', element: <Section section="reports" /> },
      { path: 'staff', element: <StaffPage /> },
      {
        path: 'clinic',
        element: <ClinicLayout />,
        children: [
          { index: true, element: <ClinicDetailsPage /> },
          { path: 'branches', element: <BranchesPage /> },
          { path: 'branches/:branchId', element: <BranchEditPage /> },
          { path: 'closures', element: <ClosureDaysPage /> },
        ],
      },
      { path: 'audit', element: <AuditPage /> },
    ],
  },
  { path: '*', element: <NotFoundPage /> },
];
