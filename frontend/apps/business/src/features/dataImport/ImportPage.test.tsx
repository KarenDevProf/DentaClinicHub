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
const reception = tenantWith(['Patients.Read', 'Patients.Create']);
const fields = [
  { key: 'lastName', required: true },
  { key: 'firstName', required: true },
  { key: 'dateOfBirth', required: false },
  { key: 'phone', required: false },
];
const summary = { total: 3, ok: 1, errors: 1, duplicates: 0, possibleDuplicates: 1, alreadyImported: 0, created: 0, skipped: 0 };
const row = (rowNumber: number, status: string, values: Record<string, string | null>, extra: object = {}) => ({
  rowNumber,
  status,
  values,
  issues: [],
  duplicateOfId: null,
  duplicateOfLabel: null,
  duplicateOfRow: null,
  entityId: null,
  ...extra,
});
const draft = {
  id: 'b1',
  kind: 'Patients',
  fileName: 'old-list.csv',
  status: 'Draft',
  createdAtUtc: '2026-12-16T08:00:00Z',
  finishedAtUtc: null,
  headers: ['Surname', 'Given', 'Born', 'Mobile'],
  fields,
  mapping: { lastName: 0, firstName: 1, phone: 3 },
  sameFileImportedBefore: true,
  summary,
  rows: [
    row(2, 'ok', { lastName: 'Sargsyan', firstName: 'Armen', phone: '+374 91 000001' }),
    row(3, 'possibleDuplicate', { lastName: 'Petrosyan', firstName: 'Hayk', phone: '+374 10 111111' }, { duplicateOfLabel: '№1 Petrosyan Anna' }),
    row(4, 'error', { lastName: null, firstName: 'Nobody', phone: null }, { issues: [{ field: 'lastName', code: 'required' }] }),
  ],
};

/**
 * jsdom files cannot go into a fetch Request body under Vitest ("cannot read the bytes of a jsdom Blob"), so the upload
 * call is answered here, before the request is built; every other call goes through the stubbed BFF.
 */
async function answerUpload(answer: (form: FormData) => { data?: unknown; error?: unknown; status: number }) {
  const { api } = await import('../../api/client');
  const post = api.POST.bind(api);
  vi.spyOn(api, 'POST').mockImplementation((async (path: string, init: { body?: unknown }) => {
    if (/\/imports\/\w+$/.test(path) && init.body instanceof FormData) {
      const { status, ...result } = answer(init.body);
      return { ...result, response: new Response(null, { status }) };
    }
    return post(path as never, init as never);
  }) as never);
}

describe('Import (task 3.10)', () => {
  it('uploads a file, maps a column, and commits the ready rows plus a ticked possible duplicate', async () => {
    let uploaded: FormData | undefined;
    let mapping: unknown;
    let committed: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/imports/patients`]: [],
      [`GET ${base}/imports/patients/b1`]: draft,
      [`PUT ${base}/imports/patients/b1/mapping`]: async (request: Request) => {
        mapping = await request.clone().json();
        return json({ ...draft, mapping: { ...draft.mapping, dateOfBirth: 2 } });
      },
      [`POST ${base}/imports/patients/b1/commit`]: async (request: Request) => {
        committed = await request.clone().json();
        return json({
          ...draft,
          status: 'Committed',
          summary: { ...summary, ok: 0, possibleDuplicates: 0, created: 2, skipped: 1 },
          rows: [
            row(2, 'created', {}, { entityId: 'p9' }),
            row(3, 'created', {}, { entityId: 'p10' }),
            row(4, 'error', {}, { issues: [{ field: 'lastName', code: 'required' }] }),
          ],
        });
      },
    });
    await answerUpload((form) => {
      uploaded = form;
      return { data: draft, status: 200 };
    });
    await renderApp(`/t/${tenantA}/patients/import`);

    expect(await screen.findByRole('link', { name: 'Excel (.xlsx)' })).toHaveAttribute('href', `${base}/imports/patients/template?format=xlsx&language=en`);
    const file = new File(['Surname;Given\n'], 'old-list.csv', { type: 'text/csv' });
    await userEvent.upload(screen.getByLabelText('File'), file);
    await userEvent.click(screen.getByRole('button', { name: 'Upload and check' }));

    expect(await screen.findByText(/This file was imported before/)).toBeInTheDocument();
    expect((uploaded?.get('file') as File).name).toBe('old-list.csv');
    const rows = screen.getAllByTestId('import-row');
    expect(rows[1]).toHaveTextContent('Possible duplicate');
    expect(rows[1]).toHaveTextContent('Matches №1 Petrosyan Anna');
    expect(rows[2]).toHaveTextContent('Last name: Required');

    await userEvent.selectOptions(screen.getByLabelText('Date of birth'), 'Born');
    await waitFor(() => expect(mapping).toEqual({ mapping: { lastName: 0, firstName: 1, phone: 3, dateOfBirth: 2 } }));

    await userEvent.click(within(screen.getAllByTestId('import-row')[1] as HTMLElement).getByLabelText('Import anyway'));
    await userEvent.click(screen.getByRole('button', { name: 'Import (2)' }));
    await waitFor(() => expect(committed).toEqual({ includeRows: [3] }));
    expect(await screen.findByText('Created: 2 of 3 rows')).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: 'Open card' })[0]).toHaveAttribute('href', `/t/${tenantA}/patients/p9`);
  });

  it('shows why a file was refused', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/imports/patients`]: [],
    });
    await answerUpload(() => ({ error: { status: 400, field: 'file', code: 'tooLong' }, status: 400 }));
    await renderApp(`/t/${tenantA}/patients/import`);
    await userEvent.upload(await screen.findByLabelText('File'), new File(['x'], 'big.xlsx'));
    await userEvent.click(screen.getByRole('button', { name: 'Upload and check' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('The file is larger than 5 MB.');
  });

  it('links to the import from the patient list only with Patients.Create', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Patients.Read']),
      [`GET ${base}/patients`]: { items: [], total: 0 },
    });
    await renderApp(`/t/${tenantA}/patients`);
    expect(await screen.findByText('No patients yet.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Import from Excel/CSV' })).not.toBeInTheDocument();
  });

  it('imports future appointments from the calendar and shows the Booking Engine reasons per row', async () => {
    const appointments = {
      ...draft,
      kind: 'Appointments',
      sameFileImportedBefore: false,
      headers: ['Date', 'Time', 'Doctor', 'Card number'],
      fields: [
        { key: 'date', required: true },
        { key: 'time', required: true },
        { key: 'doctor', required: true },
        { key: 'patientNumber', required: false },
      ],
      mapping: { date: 0, time: 1, doctor: 2, patientNumber: 3 },
      summary: { ...summary, total: 2, ok: 1, errors: 1, possibleDuplicates: 0 },
      rows: [
        row(2, 'ok', { date: '2027-01-11', time: '10:00', doctor: 'Demo Doctor', patientNumber: '1' }),
        row(3, 'error', { date: '2027-01-11', time: '10:15', doctor: 'Demo Doctor', patientNumber: '2' }, { issues: [{ field: 'time', code: 'doctorBusy' }], duplicateOfRow: 2 }),
      ],
    };
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Appointments.Read', 'Appointments.Create']),
      [`GET ${base}/imports/appointments`]: [],
      [`GET ${base}/imports/appointments/b1`]: appointments,
    });
    await answerUpload(() => ({ data: appointments, status: 200 }));
    await renderApp(`/t/${tenantA}/calendar/import`);

    expect(await screen.findByRole('heading', { name: 'Import future appointments' })).toBeInTheDocument();
    await userEvent.upload(screen.getByLabelText('File'), new File(['Date;Time\n'], 'visits.csv'));
    await userEvent.click(screen.getByRole('button', { name: 'Upload and check' }));
    const rows = await screen.findAllByTestId('import-row');
    expect(rows[1]).toHaveTextContent('Time: The doctor is already busy at this time');
    expect(rows[1]).toHaveTextContent('Repeats row 2');
    expect(screen.getByRole('button', { name: 'Import (1)' })).toBeEnabled();
  });
});
