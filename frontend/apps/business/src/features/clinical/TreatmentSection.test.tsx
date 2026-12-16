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
const doctor = tenantWith(['Clinics.Read', 'MedicalRecords.Read', 'MedicalRecords.Create', 'MedicalRecords.Finalize', 'Treatments.Create', 'Treatments.Update']);
const assistant = tenantWith(['Clinics.Read', 'MedicalRecords.Read', 'MedicalRecords.Create']);
const encounter = {
  id: 'e1',
  appointmentId: 'a1',
  patientId: 'p1',
  patientNumber: 1,
  patientName: 'Demoyan Anna',
  doctorId: 'd1',
  doctorName: 'Demo Doctor',
  appointmentStartAtUtc: '2026-12-16T06:00:00Z',
  startedAtUtc: '2026-12-16T06:05:00Z',
  completedAtUtc: null,
  status: 'Open',
  note: { status: 'Draft', draftVersion: 0, sections: { complaints: null, historyOfPresentIllness: null, examination: null, recommendations: null }, finalizedAtUtc: null, finalizedBy: null, revisions: [] },
};
const diagnosis = {
  id: 'dg1', encounterId: 'e1', tooth: 36, code: 'K02.1', text: null, createdBy: 'Demo Doctor', createdAtUtc: '2026-12-16T06:10:00Z',
  withdrawnAtUtc: null, withdrawnBy: null, withdrawnReason: null,
};
const procedure = {
  id: 'pr1', encounterId: 'e1', serviceId: 's1', serviceName: 'Light-cured filling', tooth: 36, surfaces: ['occlusal'], chartCondition: 'filling',
  doctorName: 'Demo Doctor', performedBy: 'Demo Doctor', performedAtUtc: '2026-12-16T06:20:00Z', voidedAtUtc: null, voidReason: null,
};
const common = {
  'GET /bff/user': signedInUser,
  [`GET ${base}/encounters/e1`]: encounter,
  [`GET ${base}/patients/p1/medical-alerts`]: { recorded: false, alerts: [] },
  [`GET ${base}/patients/p1/dental-chart`]: { atUtc: '2026-12-16T06:00:00Z', teeth: [] },
  [`GET ${base}/dental-chart/catalog`]: {
    conditions: [{ code: 'filling', kind: 'Restoration', onSurfaces: true }],
    teeth: [{ tooth: 36, primary: false, surfaces: ['mesial', 'distal', 'occlusal', 'buccal', 'lingual'] }],
  },
  [`GET ${base}/diagnosis-codes`]: ['K02.0', 'K02.1'],
  [`GET ${base}/services`]: [{ id: 's1', categoryId: 'c1', name: 'Light-cured filling', description: null, durationMinutes: 60, classificationCode: null,
    healthServiceCode: null, isArchived: false, price: 20000, branchPrices: [], doctors: [], recallIntervalMonths: null, chartCondition: 'filling' }],
};

describe('Diagnoses and procedures at a visit', () => {
  it('adds a coded diagnosis on a tooth and a done procedure on its surface', async () => {
    let treatment = { diagnoses: [] as unknown[], procedures: [] as unknown[] };
    const sent: unknown[] = [];
    stubBff({
      ...common,
      [`GET ${base}`]: doctor,
      [`GET ${base}/encounters/e1/treatment`]: () => json(treatment),
      [`POST ${base}/encounters/e1/diagnoses`]: async (request: Request) => {
        sent.push(await request.clone().json());
        treatment = { ...treatment, diagnoses: [diagnosis] };
        return json(treatment);
      },
      [`POST ${base}/encounters/e1/procedures`]: async (request: Request) => {
        sent.push(await request.clone().json());
        treatment = { ...treatment, procedures: [procedure] };
        return json(treatment);
      },
    });
    await renderApp(`/t/${tenantA}/encounters/e1`);

    const add = await screen.findByRole('form', { name: 'Add diagnosis' });
    await userEvent.selectOptions(within(add).getByLabelText('Tooth'), '36');
    await userEvent.selectOptions(within(add).getByLabelText('ICD-10 code'), 'K02.1');
    await userEvent.click(within(add).getByRole('button', { name: 'Add diagnosis' }));
    expect(await screen.findByTestId('diagnosis-list')).toHaveTextContent('Tooth 36 · K02.1 Caries of dentine');

    const done = screen.getByRole('form', { name: 'Mark as done' });
    await userEvent.selectOptions(within(done).getByLabelText('Service from the price list'), 's1');
    await userEvent.selectOptions(within(done).getByLabelText('Tooth'), '36');
    await userEvent.click(within(done).getByLabelText('occlusal'));
    await userEvent.click(within(done).getByRole('button', { name: 'Mark as done' }));

    await waitFor(() =>
      expect(sent).toEqual([
        { tooth: 36, code: 'K02.1', text: null },
        { serviceId: 's1', tooth: 36, surfaces: ['occlusal'], note: null, treatmentPlanItemId: null },
      ]),
    );
    expect(await screen.findByTestId('procedure-list')).toHaveTextContent('Light-cured filling · Tooth 36 (occlusal) · Demo Doctor');
    expect(screen.getByTestId('procedure-list')).toHaveTextContent('Dental chart: Filling');
  });

  it('withdraws a diagnosis with a reason and keeps it visible', async () => {
    let withdrawn: unknown;
    stubBff({
      ...common,
      [`GET ${base}`]: doctor,
      [`GET ${base}/encounters/e1/treatment`]: { diagnoses: [diagnosis], procedures: [] },
      [`POST ${base}/encounters/e1/diagnoses/dg1/withdraw`]: async (request: Request) => {
        withdrawn = await request.clone().json();
        return json({ diagnoses: [{ ...diagnosis, withdrawnAtUtc: '2026-12-16T06:30:00Z', withdrawnBy: 'Demo Doctor', withdrawnReason: 'Wrong tooth' }], procedures: [] });
      },
    });
    await renderApp(`/t/${tenantA}/encounters/e1`);

    const list = await screen.findByTestId('diagnosis-list');
    await userEvent.click(within(list).getByRole('button', { name: 'Withdraw' }));
    await userEvent.type(within(list).getByLabelText(/^Reason/), 'Wrong tooth');
    await userEvent.click(within(list).getByRole('button', { name: 'Withdraw diagnosis' }));

    await waitFor(() => expect(withdrawn).toEqual({ reason: 'Wrong tooth' }));
    expect(await screen.findByText('Withdrawn: Demo Doctor · Wrong tooth')).toBeInTheDocument();
  });

  it('lets an assistant add diagnoses but not procedures', async () => {
    stubBff({
      ...common,
      [`GET ${base}`]: assistant,
      [`GET ${base}/encounters/e1/treatment`]: { diagnoses: [], procedures: [] },
    });
    await renderApp(`/t/${tenantA}/encounters/e1`);

    expect(await screen.findByRole('form', { name: 'Add diagnosis' })).toBeInTheDocument();
    expect(screen.queryByRole('form', { name: 'Mark as done' })).not.toBeInTheDocument();
  });

  it('does an item of an approved plan: service, tooth and surfaces come from the item', async () => {
    const sent: unknown[] = [];
    const planItem = {
      id: 'i1', sequence: 2, serviceId: 's1', serviceName: 'Light-cured filling', tooth: 36, surfaces: ['occlusal'], description: null, price: 20000,
      discount: 0, total: 20000, currency: 'AMD', doctorId: null, doctorName: null, recallIntervalMonths: null, status: 'Scheduled', appointmentId: 'a1',
      appointmentStartAtUtc: '2026-12-16T06:00:00Z', appointmentStatus: 'InProgress', procedureId: null, encounterId: null, completedAtUtc: null,
      cancelReason: null, allowedActions: ['edit', 'changePrice', 'cancel', 'complete'],
    };
    stubBff({
      ...common,
      [`GET ${base}`]: tenantWith(['Clinics.Read', 'MedicalRecords.Read', 'MedicalRecords.Create', 'Treatments.Read', 'Treatments.Create']),
      [`GET ${base}/encounters/e1/treatment`]: { diagnoses: [], procedures: [] },
      [`GET ${base}/patients/p1/treatment-plans`]: {
        plans: [{ id: 'pl1', title: 'Caries treatment', status: 'InProgress', items: [planItem, { ...planItem, id: 'i2', status: 'Completed', allowedActions: [] }] }],
      },
      [`POST ${base}/encounters/e1/procedures`]: async (request: Request) => {
        sent.push(await request.clone().json());
        return json({ diagnoses: [], procedures: [{ ...procedure, treatmentPlanItemId: 'i1' }] });
      },
    });
    await renderApp(`/t/${tenantA}/encounters/e1`);

    const done = await screen.findByRole('form', { name: 'Mark as done' });
    const select = await within(done).findByLabelText('Treatment plan item');
    expect(within(select).getAllByRole('option')).toHaveLength(2); // the done item is not offered
    await userEvent.selectOptions(select, 'i1');
    await userEvent.click(within(done).getByRole('button', { name: 'Mark as done' }));

    await waitFor(() => expect(sent).toEqual([{ serviceId: 's1', tooth: 36, surfaces: ['occlusal'], note: null, treatmentPlanItemId: 'i1' }]));
    expect(await screen.findByTestId('procedure-list')).toHaveTextContent('for a plan item');
  });
});
