import type { RouteObject } from 'react-router';
import { BranchEditPage } from '../features/clinic/BranchEditPage';
import { BranchesPage } from '../features/clinic/BranchesPage';
import { ClinicDetailsPage } from '../features/clinic/ClinicDetailsPage';
import { ClinicLayout } from '../features/clinic/ClinicLayout';
import { ClosureDaysPage } from '../features/clinic/ClosureDaysPage';
import { EncounterPage } from '../features/clinical/EncounterPage';
import { ImportPage } from '../features/dataImport/ImportPage';
import { PatientPage } from '../features/patients/PatientPage';
import { RecallPage } from '../features/patients/RecallPage';
import { PatientsPage } from '../features/patients/PatientsPage';
import { ServiceEditPage } from '../features/services/ServiceEditPage';
import { ServicesPage } from '../features/services/ServicesPage';
import { MemberPage } from '../features/staff/MemberPage';
import { StaffPage } from '../features/staff/StaffPage';
import { AuditPage } from '../pages/AuditPage';
import { NotFoundPage } from '../pages/NotFoundPage';
import { Section } from '../pages/Section';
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
      {
        // The calendar library is large; it loads only when the calendar is opened.
        path: 'calendar',
        lazy: async () => ({ Component: (await import('../features/calendar/CalendarPage')).CalendarPage }),
      },
      { path: 'calendar/import', element: <ImportPage kind="appointments" /> },
      { path: 'patients', element: <PatientsPage /> },
      { path: 'patients/recall', element: <RecallPage /> },
      { path: 'patients/import', element: <ImportPage kind="patients" /> },
      { path: 'patients/:patientId', element: <PatientPage /> },
      { path: 'encounters/:encounterId', element: <EncounterPage /> },
      { path: 'finance', element: <Section section="finance" /> },
      { path: 'reports', element: <Section section="reports" /> },
      {
        path: 'staff',
        children: [
          { index: true, element: <StaffPage /> },
          { path: ':membershipId', element: <MemberPage /> },
        ],
      },
      {
        path: 'clinic',
        element: <ClinicLayout />,
        children: [
          { index: true, element: <ClinicDetailsPage /> },
          { path: 'branches', element: <BranchesPage /> },
          { path: 'branches/:branchId', element: <BranchEditPage /> },
          { path: 'closures', element: <ClosureDaysPage /> },
          { path: 'services', element: <ServicesPage /> },
          { path: 'services/import', element: <ImportPage kind="services" /> },
          { path: 'services/:serviceId', element: <ServiceEditPage /> },
        ],
      },
      { path: 'audit', element: <AuditPage /> },
    ],
  },
  { path: '*', element: <NotFoundPage /> },
];
