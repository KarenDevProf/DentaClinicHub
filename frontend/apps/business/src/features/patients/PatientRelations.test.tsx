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
const reception = tenantWith(['Patients.Read', 'Patients.Create', 'Patients.Update']);
const accountant = tenantWith(['Patients.Read']);
const child = {
  id: 'c1',
  patientNumber: 2,
  firstName: 'Aram',
  lastName: 'Demoyan',
  middleName: null,
  dateOfBirth: '2015-09-03',
  gender: null,
  phone: null,
  email: null,
  address: null,
  preferredLanguage: 'hy-AM',
  emergencyContact: null,
  source: null,
  hasPublicServicesNumber: false,
  isMinor: true,
  hasActiveDataConsent: false,
  isArchived: false,
  createdAtUtc: '2026-12-15T08:00:00Z',
  updatedAtUtc: '2026-12-15T08:00:00Z',
};
const mother = {
  id: 'g1',
  guardianPatientId: 'p1',
  guardianPatientNumber: 1,
  displayName: 'Demoyan Anna',
  phone: '+37477000101',
  relationship: 'Mother',
  authorityDocument: null as string | null,
  authorityConfirmedAtUtc: null as string | null,
  isAuthorityConfirmed: false,
};
const template = { kind: 'PersonalData', version: 'pd-2026-12-draft', isDraft: true, text: { hy: 'Տեքստ', ru: 'Текст', en: 'Consent text' } };

describe('Patient card sections', () => {
  it('shows the minor and missing consent, then confirms authority and records a consent signed by the representative', async () => {
    let guardian = mother;
    let recorded: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/c1`]: child,
      [`GET ${base}/patients/c1/guardians`]: () => json([guardian]),
      [`POST ${base}/patients/c1/guardians/g1/confirm-authority`]: async (request: Request) => {
        const body = (await request.clone().json()) as { document: string };
        guardian = { ...mother, authorityDocument: body.document, authorityConfirmedAtUtc: '2026-12-15T09:00:00Z', isAuthorityConfirmed: true };
        return json(guardian);
      },
      [`GET ${base}/consent-templates`]: [template],
      [`GET ${base}/patients/c1/consents`]: [],
      [`POST ${base}/patients/c1/consents`]: async (request: Request) => {
        recorded = await request.clone().json();
        return json({});
      },
    });
    await renderApp(`/t/${tenantA}/patients/c1`);

    const status = await screen.findByTestId('patient-status');
    expect(status).toHaveTextContent('Minor');
    expect(status).toHaveTextContent('No data consent');

    await userEvent.click(screen.getByRole('tab', { name: 'Representatives' }));
    const row = await screen.findByTestId('guardian');
    expect(row).toHaveTextContent('Demoyan Anna');
    expect(row).toHaveTextContent('Authority not confirmed');
    await userEvent.type(within(row).getByLabelText(/^Document checked/), 'Birth certificate');
    await userEvent.click(within(row).getByRole('button', { name: 'Confirm authority' }));
    await waitFor(() => expect(screen.getByTestId('guardian')).toHaveTextContent('Authority confirmed: Birth certificate'));

    await userEvent.click(screen.getByRole('tab', { name: 'Consents' }));
    expect(await screen.findByRole('note')).toHaveTextContent('a lawyer must approve it');
    expect(await screen.findByLabelText('Signed by')).toHaveValue('g1');
    await userEvent.click(screen.getByRole('button', { name: 'Record signed consent' }));
    await waitFor(() => expect(recorded).toEqual({ kind: 'PersonalData', method: 'Paper', guardianId: 'g1' }));
    expect(window.location.search).toBe('?tab=consents');
  });

  it('shows a representative error from the server in words', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/c1`]: child,
      [`GET ${base}/patients/c1/guardians`]: [],
      [`POST ${base}/patients/c1/guardians`]: () => json({ field: 'guardianPatientId', code: 'guardianMinor' }, 400),
      [`GET ${base}/patients`]: { items: [{ id: 'k2', patientNumber: 7, fullName: 'Demoyan Lusine', dateOfBirth: '2012-01-01', phone: null, isArchived: false }], total: 1, page: 1, pageSize: 25 },
    });
    await renderApp(`/t/${tenantA}/patients/c1?tab=guardians`);

    await userEvent.type(await screen.findByLabelText('Find a card'), 'Lusine');
    await userEvent.click(await screen.findByRole('button', { name: '№7 Demoyan Lusine' }));
    await userEvent.click(screen.getByRole('button', { name: 'Add' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A representative must be an adult');
  });

  it('lets only the author edit a note and hides editing from a read-only role', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: accountant,
      [`GET ${base}/patients/c1`]: child,
      [`GET ${base}/patients/c1/notes`]: [
        { id: 'n1', text: 'Prefers mornings', author: 'Reception', createdAtUtc: '2026-12-15T08:00:00Z', updatedAtUtc: '2026-12-15T08:00:00Z', canEdit: false, canRemove: false },
      ],
    });
    await renderApp(`/t/${tenantA}/patients/c1?tab=notes`);

    expect(await screen.findByTestId('note')).toHaveTextContent('Prefers mornings');
    expect(screen.queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Remove' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('New note')).not.toBeInTheDocument();
  });

  it('lists the activity with translated field names', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/c1`]: child,
      [`GET ${base}/patients/c1/activity`]: [
        { occurredAtUtc: '2026-12-15T09:00:00Z', subject: 'Patient', action: 'Updated', changedFields: ['Phone', 'DateOfBirth'], user: 'Reception' },
      ],
    });
    await renderApp(`/t/${tenantA}/patients/c1?tab=activity`);

    const row = await screen.findByTestId('activity-row');
    expect(row).toHaveTextContent('Card');
    expect(row).toHaveTextContent('Changed');
    expect(row).toHaveTextContent('Phone, Date of birth');
    expect(row).toHaveTextContent('Reception');
  });
});
