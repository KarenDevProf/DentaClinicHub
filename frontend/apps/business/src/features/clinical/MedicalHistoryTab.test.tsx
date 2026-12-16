import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../../i18n';
import { json, signedInUser, stubBff, tenantA } from '../../test/fakeBff';
import { renderApp, tenantWith } from '../../test/renderApp';

beforeAll(async () => {
  await initI18n('en');
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.resetModules();
});

const base = `/api/v1/tenants/${tenantA}`;
const doctor = tenantWith(['Patients.Read', 'Patients.Update', 'MedicalRecords.Read', 'MedicalRecords.Create']);
const reception = tenantWith(['Patients.Read', 'Patients.Update']);
const patient = {
  id: 'p1',
  patientNumber: 1,
  firstName: 'Anna',
  lastName: 'Demoyan',
  middleName: null,
  dateOfBirth: '1988-04-12',
  gender: null,
  phone: null,
  email: null,
  address: null,
  preferredLanguage: 'hy-AM',
  emergencyContact: null,
  source: null,
  hasPublicServicesNumber: false,
  isMinor: false,
  hasActiveDataConsent: true,
  isArchived: false,
  createdAtUtc: '2026-12-15T08:00:00Z',
  updatedAtUtc: '2026-12-15T08:00:00Z',
};
const empty = {
  version: 0,
  allergies: null,
  noKnownAllergies: false,
  chronicConditions: null,
  medications: null,
  contraindications: null,
  pregnancy: 'Unknown',
  notes: null,
  alerts: [],
  savedAtUtc: null,
  savedBy: null,
};

describe('Medical history', () => {
  it('shows "not recorded", saves the first version on top of version 0 and then shows the allergy warning', async () => {
    let current: Record<string, unknown> = empty;
    let saved: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: doctor,
      [`GET ${base}/patients/p1`]: patient,
      [`GET ${base}/patients/p1/medical-history`]: () => json(current),
      [`GET ${base}/patients/p1/medical-alerts`]: () =>
        json({ recorded: current.version !== 0, alerts: (current.alerts as unknown[] | undefined) ?? [] }),
      [`PUT ${base}/patients/p1/medical-history`]: async (request: Request) => {
        saved = await request.clone().json();
        current = {
          ...empty,
          version: 1,
          allergies: 'Lidocaine',
          alerts: [{ kind: 'allergy', text: 'Lidocaine' }],
          savedAtUtc: '2026-12-16T08:00:00Z',
          savedBy: 'Demo Doctor',
        };
        return json(current);
      },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=medical`);

    expect(await screen.findByTestId('medical-version')).toHaveTextContent('Medical history not recorded yet');
    await userEvent.type(screen.getByLabelText('Allergies'), 'Lidocaine');
    // Listing allergies and "none" at once is not possible.
    expect(screen.getByLabelText(/No known allergies/)).toBeDisabled();
    await userEvent.selectOptions(screen.getByLabelText('Pregnancy'), 'No');
    await userEvent.click(screen.getByRole('button', { name: 'Save a new version' }));

    await waitFor(() =>
      expect(saved).toEqual({
        basedOnVersion: 0,
        allergies: 'Lidocaine',
        noKnownAllergies: false,
        chronicConditions: null,
        medications: null,
        contraindications: null,
        pregnancy: 'No',
        notes: null,
      }),
    );
    expect(await screen.findByTestId('medical-version')).toHaveTextContent('Version 1 · Demo Doctor');
    expect(await screen.findByRole('note', { name: 'Attention before treatment' })).toHaveTextContent('Allergy: Lidocaine');
  });

  it('explains that someone else saved meanwhile', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: doctor,
      [`GET ${base}/patients/p1`]: patient,
      [`GET ${base}/patients/p1/medical-history`]: empty,
      [`GET ${base}/patients/p1/medical-alerts`]: { recorded: false, alerts: [] },
      [`PUT ${base}/patients/p1/medical-history`]: () => json({ status: 409, title: 'x', code: 'CONCURRENT_CHANGE' }, 409),
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=medical`);

    await userEvent.type(await screen.findByLabelText('Current medications'), 'Aspirin');
    await userEvent.click(screen.getByRole('button', { name: 'Save a new version' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Someone else has just changed the medical history');
  });

  it('has no medical tab and asks for no medical data without MedicalRecords.Read', async () => {
    const requests = stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/p1`]: patient,
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=medical`);

    expect(await screen.findByTestId('patient-title')).toHaveTextContent('Demoyan Anna');
    expect(screen.queryByRole('tab', { name: 'Medical history' })).not.toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Overview' })).toHaveAttribute('aria-selected', 'true');
    expect(requests.some((r) => r.url.includes('/medical'))).toBe(false);
  });
});
