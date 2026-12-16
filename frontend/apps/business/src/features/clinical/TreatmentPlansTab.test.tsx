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
const doctor = tenantWith(['Patients.Read', 'MedicalRecords.Read', 'Treatments.Read', 'Treatments.Create', 'Treatments.Update', 'Appointments.Create']);
const assistant = tenantWith(['Patients.Read', 'MedicalRecords.Read', 'Treatments.Read']);
const reception = tenantWith(['Patients.Read', 'Appointments.Read', 'Appointments.Create']);
const patient = {
  id: 'p1', patientNumber: 1, firstName: 'Anna', lastName: 'Demoyan', middleName: null, dateOfBirth: '1988-04-12', gender: null, phone: null,
  email: null, address: null, preferredLanguage: 'hy-AM', emergencyContact: null, source: null, hasPublicServicesNumber: false, isMinor: false,
  hasActiveDataConsent: true, isArchived: false, createdAtUtc: '2026-12-15T08:00:00Z', updatedAtUtc: '2026-12-15T08:00:00Z',
};
const item = {
  id: 'i1', sequence: 1, serviceId: 's1', serviceName: 'Light-cured filling', tooth: 36, surfaces: ['occlusal'], description: 'Composite',
  price: 20000, discount: 2000, total: 18000, currency: 'AMD', doctorId: 'd1', doctorName: 'Demo Doctor', recallIntervalMonths: null,
  status: 'Planned', appointmentId: null, appointmentStartAtUtc: null, appointmentStatus: null, procedureId: null, encounterId: null,
  completedAtUtc: null, cancelReason: null, allowedActions: ['edit', 'changePrice', 'cancel'],
};
const draft = {
  id: 'pl1', patientId: 'p1', title: 'Caries treatment', status: 'Draft', branchId: null, createdBy: 'Demo Doctor', createdAtUtc: '2026-12-16T08:00:00Z',
  approvedBy: null, approvedAtUtc: null, cancelReason: null, total: 18000, completedTotal: 0, currency: 'AMD', items: [item],
  history: [{ id: 'h1', itemId: null, action: 'created', userName: 'Demo Doctor', atUtc: '2026-12-16T08:00:00Z', oldAmount: null, oldDiscount: null, newAmount: null, newDiscount: null, reason: null }],
  allowedActions: ['propose', 'addItem', 'reorder', 'cancel'],
};
const options = {
  services: [{ serviceId: 's1', name: 'Light-cured filling', price: 20000, recallIntervalMonths: null }],
  doctors: [{ doctorId: 'd1', name: 'Demo Doctor' }],
};
const catalog = {
  conditions: [],
  teeth: [{ tooth: 36, primary: false, surfaces: ['mesial', 'distal', 'occlusal', 'buccal', 'lingual'] }],
};

describe('Treatment plans', () => {
  it('adds an item with a tooth, surfaces and a discount, then proposes the plan', async () => {
    const sent: unknown[] = [];
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: doctor,
      [`GET ${base}/patients/p1`]: patient,
      [`GET ${base}/patients/p1/medical-alerts`]: { recorded: false, alerts: [] },
      [`GET ${base}/patients/p1/treatment-plans`]: { plans: [draft] },
      [`GET ${base}/treatment-plans/options`]: options,
      [`GET ${base}/dental-chart/catalog`]: catalog,
      [`POST ${base}/treatment-plans/pl1/items`]: async (request: Request) => {
        sent.push(await request.clone().json());
        return json(draft);
      },
      [`POST ${base}/treatment-plans/pl1/propose`]: () => {
        sent.push('propose');
        return json({ ...draft, status: 'Proposed' });
      },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=plans`);

    const plan = await screen.findByRole('region', { name: 'Caries treatment' });
    expect(within(plan).getByTestId('plan-total')).toHaveTextContent('18,000');
    expect(within(plan).getByTestId('plan-items')).toHaveTextContent('Light-cured filling · Tooth 36 (occlusal)');

    const add = within(plan).getByRole('form', { name: 'Add item' });
    await within(add).findByRole('option', { name: /Light-cured filling ·/ });
    await userEvent.selectOptions(within(add).getByLabelText('Service'), 's1');
    await userEvent.selectOptions(within(add).getByLabelText('Tooth'), '36');
    await userEvent.click(within(add).getByLabelText('distal'));
    await userEvent.type(within(add).getByLabelText('Discount'), '1000');
    await userEvent.click(within(add).getByRole('button', { name: 'Add item' }));
    await userEvent.click(within(plan).getByRole('button', { name: 'Propose to the patient' }));

    await waitFor(() =>
      expect(sent).toEqual([
        { serviceId: 's1', tooth: 36, surfaces: ['distal'], description: null, doctorId: null, discount: 1000, recallIntervalMonths: null },
        'propose',
      ]),
    );
  });

  it('shows plans read-only to an assistant', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: assistant,
      [`GET ${base}/patients/p1`]: patient,
      [`GET ${base}/patients/p1/medical-alerts`]: { recorded: false, alerts: [] },
      [`GET ${base}/patients/p1/treatment-plans`]: { plans: [{ ...draft, status: 'Approved', allowedActions: ['reorder', 'cancel'] }] },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=plans`);

    const plan = await screen.findByRole('region', { name: 'Caries treatment' });
    expect(within(plan).getByTestId('plan-status')).toHaveTextContent('Approved');
    expect(within(plan).queryByRole('button')).toBeNull();
    expect(screen.queryByRole('form', { name: 'Create plan' })).toBeNull();
  });

  it('hides the tab from the reception', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/p1`]: patient,
      [`GET ${base}/patients/p1/appointments`]: [],
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=plans`);
    expect(await screen.findByRole('tab', { name: 'Overview' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.queryByRole('tab', { name: 'Treatment plans' })).toBeNull();
  });
});
