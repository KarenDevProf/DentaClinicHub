import { screen, waitFor, within } from '@testing-library/react';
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
const doctor = tenantWith(['Patients.Read', 'MedicalRecords.Read', 'MedicalRecords.Create']);
const viewer = tenantWith(['Patients.Read', 'MedicalRecords.Read']);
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
const catalog = {
  conditions: [
    { code: 'healthy', kind: 'Finding', onSurfaces: false },
    { code: 'caries', kind: 'Finding', onSurfaces: true },
    { code: 'crown', kind: 'Restoration', onSurfaces: false },
  ],
  teeth: [
    { tooth: 11, primary: false, surfaces: ['mesial', 'distal', 'incisal', 'labial', 'palatal'] },
    { tooth: 36, primary: false, surfaces: ['mesial', 'distal', 'occlusal', 'buccal', 'lingual'] },
  ],
};
const record = (tooth: number, conditions: { code: string; surfaces: string[] }[], version = 1) => ({
  tooth,
  version,
  conditions,
  note: null,
  encounterId: null,
  reason: null,
  recordedBy: 'Demo Doctor',
  recordedAtUtc: '2026-12-16T08:00:00Z',
});
const common = {
  'GET /bff/user': signedInUser,
  [`GET ${base}/patients/p1`]: patient,
  [`GET ${base}/patients/p1/medical-alerts`]: { recorded: false, alerts: [] },
  [`GET ${base}/dental-chart/catalog`]: catalog,
};

describe('Dental chart', () => {
  it('shows "no data" by default, records caries on a surface of the chosen tooth and then shows it in words', async () => {
    let teeth: unknown[] = [record(11, [{ code: 'healthy', surfaces: [] }])];
    let saved: unknown;
    stubBff({
      ...common,
      [`GET ${base}`]: doctor,
      [`GET ${base}/patients/p1/dental-chart`]: () => json({ atUtc: '2026-12-16T09:00:00Z', teeth }),
      [`PUT ${base}/patients/p1/dental-chart/teeth/36`]: async (request: Request) => {
        saved = await request.clone().json();
        const added = record(36, [{ code: 'caries', surfaces: ['occlusal'] }]);
        teeth = [...teeth, added];
        return json(added);
      },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=chart`);

    expect(await screen.findByRole('button', { name: 'Tooth 11: Healthy (confirmed)' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Tooth 36: no data' }));
    const form = screen.getByRole('form', { name: 'State of tooth 36' });
    await userEvent.click(within(form).getByLabelText(/^Caries/));
    await userEvent.click(within(form).getByLabelText('occlusal'));
    // Surfaces come from the server's list for the tooth: a molar has no incisal edge.
    expect(within(form).queryByLabelText('incisal')).not.toBeInTheDocument();
    await userEvent.click(within(form).getByRole('button', { name: 'Save tooth state' }));

    await waitFor(() =>
      expect(saved).toEqual({ basedOnVersion: 0, conditions: [{ code: 'caries', surfaces: ['occlusal'] }], note: null, encounterId: null, reason: null }),
    );
    expect(await screen.findByRole('button', { name: 'Tooth 36: Caries (occlusal)' })).toHaveTextContent('C');
  });

  it('shows the chart as of a date without a form', async () => {
    const requests = stubBff({
      ...common,
      [`GET ${base}`]: doctor,
      [`GET ${base}/patients/p1/dental-chart`]: { atUtc: '2026-12-01T19:59:00Z', teeth: [record(36, [{ code: 'caries', surfaces: ['occlusal'] }])] },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=chart`);

    await userEvent.type(await screen.findByLabelText('Chart as of'), '2026-12-01');
    await waitFor(() => expect(requests.some((r) => r.url.includes('dental-chart?at='))).toBe(true));
    await userEvent.click(await screen.findByRole('button', { name: 'Tooth 36: Caries (occlusal)' }));
    expect(screen.getByTestId('tooth-state')).toHaveTextContent('Caries (occlusal)');
    expect(screen.queryByRole('form', { name: 'State of tooth 36' })).not.toBeInTheDocument();
  });

  it('is read-only without MedicalRecords.Create', async () => {
    stubBff({
      ...common,
      [`GET ${base}`]: viewer,
      [`GET ${base}/patients/p1/dental-chart`]: { atUtc: '2026-12-16T09:00:00Z', teeth: [] },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=chart`);

    await userEvent.click(await screen.findByRole('button', { name: 'Tooth 11: no data' }));
    expect(screen.getByTestId('tooth-state')).toHaveTextContent('no data');
    expect(screen.queryByRole('form', { name: 'State of tooth 11' })).not.toBeInTheDocument();
  });
});
