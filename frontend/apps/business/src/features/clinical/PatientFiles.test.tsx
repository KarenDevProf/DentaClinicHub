import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../../i18n';
import { signedInUser, stubBff, tenantA } from '../../test/fakeBff';
import { renderApp, tenantWith } from '../../test/renderApp';

beforeAll(async () => {
  await initI18n('en');
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  vi.resetModules();
});

const base = `/api/v1/tenants/${tenantA}`;
const doctor = tenantWith(['Patients.Read', 'MedicalRecords.Read', 'MedicalRecords.Create', 'MedicalRecords.Finalize']);
const assistant = tenantWith(['Patients.Read', 'MedicalRecords.Read', 'MedicalRecords.Create']);
const reception = tenantWith(['Patients.Read', 'Appointments.Read']);
const patient = {
  id: 'p1', patientNumber: 1, firstName: 'Anna', lastName: 'Demoyan', middleName: null, dateOfBirth: '1988-04-12', gender: null, phone: null,
  email: null, address: null, preferredLanguage: 'hy-AM', emergencyContact: null, source: null, hasPublicServicesNumber: false, isMinor: false,
  hasActiveDataConsent: true, isArchived: false, createdAtUtc: '2026-12-15T08:00:00Z', updatedAtUtc: '2026-12-15T08:00:00Z',
};
const file = (id: string, extra: Record<string, unknown> = {}) => ({
  id, patientId: 'p1', category: 'Xray', fileName: `${id}.png`, description: null, contentType: 'image/png', size: 2048, encounterId: null,
  tooth: 36, scanStatus: 'Clean', uploadedBy: 'Demo Doctor', uploadedAtUtc: '2026-12-16T08:00:00Z', withdrawnAtUtc: null, withdrawnBy: null,
  withdrawnReason: null, ...extra,
});
const catalog = { conditions: [], teeth: [{ tooth: 36, primary: false, surfaces: ['occlusal'] }] };

function routes(tenant: unknown, files: unknown) {
  return {
    'GET /bff/user': signedInUser,
    [`GET ${base}`]: tenant,
    [`GET ${base}/patients/p1`]: patient,
    [`GET ${base}/patients/p1/medical-alerts`]: { recorded: false, alerts: [] },
    [`GET ${base}/patients/p1/files`]: files,
    [`GET ${base}/dental-chart/catalog`]: catalog,
  };
}

describe('Patient files (task 4.6)', () => {
  it('uploads an X-ray for a tooth; it stays "being checked" until the server has checked it', async () => {
    let listed = [file('after', { uploadedAtUtc: '2026-12-16T09:00:00Z' })];
    stubBff({ ...routes(doctor, undefined), [`GET ${base}/patients/p1/files`]: () => new Response(JSON.stringify(listed), { headers: { 'Content-Type': 'application/json' } }) });
    // jsdom files cannot go into a fetch body under Vitest: the upload call is answered before the request is built.
    const { api } = await import('../../api/client');
    let sent: FormData | undefined;
    vi.spyOn(api, 'POST').mockImplementation((async (_path: string, init: { body?: unknown }) => {
      sent = init.body as FormData;
      const uploaded = file('scan', { fileName: 'scan.png', scanStatus: 'Pending' });
      listed = [uploaded, ...listed];
      return { data: uploaded, response: new Response(null, { status: 200 }) };
    }) as never);
    await renderApp(`/t/${tenantA}/patients/p1?tab=files`);

    const form = await screen.findByRole('form', { name: 'Upload' });
    await screen.findByRole('option', { name: '36' });
    await userEvent.upload(within(form).getByLabelText('File'), new File([new Uint8Array([0x89, 0x50])], 'scan.png', { type: 'image/png' }));
    await userEvent.selectOptions(within(form).getByLabelText('Tooth'), '36');
    await userEvent.click(within(form).getByRole('button', { name: 'Upload' }));

    await waitFor(() => expect(sent).toBeDefined());
    expect([sent?.get('category'), sent?.get('tooth'), (sent?.get('file') as File).name]).toEqual(['Xray', '36', 'scan.png']);
    await waitFor(() => expect(screen.getAllByTestId('patient-file')).toHaveLength(2));
    const [pending] = screen.getAllByTestId('patient-file') as [HTMLElement];
    expect(pending).toHaveTextContent('being checked');
    expect(within(pending).queryByRole('button', { name: 'View' })).not.toBeInTheDocument();
    expect(within(pending).queryByRole('link', { name: 'Download' })).not.toBeInTheDocument();
  });

  it('views an image with zoom and compares two images before and after', async () => {
    stubBff(routes(doctor, [file('after', { uploadedAtUtc: '2026-12-16T09:00:00Z' }), file('before')]));
    await renderApp(`/t/${tenantA}/patients/p1?tab=files`);

    const [after, before] = (await screen.findAllByTestId('patient-file')) as [HTMLElement, HTMLElement];
    expect(within(after).getByRole('link', { name: 'Download' })).toHaveAttribute('href', `${base}/files/after/content?download=true`);
    await userEvent.click(within(after).getByRole('button', { name: 'View' }));
    const viewer = screen.getByRole('region', { name: 'Viewer' });
    expect(within(viewer).getByRole('img')).toHaveAttribute('src', `${base}/files/after/content`);
    await userEvent.click(within(viewer).getByRole('button', { name: 'Zoom in' }));
    expect(within(viewer).getByTestId('zoom')).toHaveTextContent('150%');
    await userEvent.click(within(viewer).getByRole('button', { name: 'Close' }));

    await userEvent.click(within(after).getByRole('checkbox', { name: 'Compare' }));
    await userEvent.click(within(before).getByRole('checkbox', { name: 'Compare' }));
    await userEvent.click(screen.getByRole('button', { name: 'Compare selected' }));
    const pair = screen.getByRole('region', { name: 'Before and after' });
    expect(within(pair).getAllByRole('img').map((i) => i.getAttribute('src'))).toEqual([`${base}/files/before/content`, `${base}/files/after/content`]);
  });

  it('an assistant uploads but does not withdraw; a withdrawn or infected file is never opened', async () => {
    stubBff(routes(assistant, [
      file('wrong', { withdrawnAtUtc: '2026-12-16T10:00:00Z', withdrawnBy: 'Demo Doctor', withdrawnReason: 'Wrong patient' }),
      file('virus', { scanStatus: 'Infected', contentType: 'application/pdf', fileName: 'virus.pdf' }),
    ]));
    await renderApp(`/t/${tenantA}/patients/p1?tab=files`);

    const [wrong, virus] = (await screen.findAllByTestId('patient-file')) as [HTMLElement, HTMLElement];
    expect(screen.getByRole('form', { name: 'Upload' })).toBeInTheDocument();
    expect(wrong).toHaveTextContent('withdrawn by Demo Doctor: Wrong patient');
    expect(virus).toHaveTextContent('infected, deleted');
    for (const row of [wrong, virus]) {
      expect(within(row).queryByRole('link')).not.toBeInTheDocument();
      expect(within(row).queryByRole('button', { name: 'Withdraw' })).not.toBeInTheDocument();
    }
  });

  it('the reception does not see the files tab', async () => {
    stubBff({ ...routes(reception, []), [`GET ${base}/patients/p1/appointments`]: [] });
    await renderApp(`/t/${tenantA}/patients/p1?tab=files`);

    await screen.findByTestId('patient-title');
    expect(screen.queryByRole('tab', { name: 'Files' })).not.toBeInTheDocument();
    expect(screen.queryByRole('form', { name: 'Upload' })).not.toBeInTheDocument();
  });
});
