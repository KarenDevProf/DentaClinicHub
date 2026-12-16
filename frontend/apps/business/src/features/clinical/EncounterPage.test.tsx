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
const doctor = tenantWith(['Patients.Read', 'Appointments.Update', 'MedicalRecords.Read', 'MedicalRecords.Create', 'MedicalRecords.Finalize']);
const assistant = tenantWith(['Patients.Read', 'Appointments.Update', 'MedicalRecords.Read', 'MedicalRecords.Create']);
type Sections = Record<'complaints' | 'historyOfPresentIllness' | 'examination' | 'recommendations', string | null>;
const blank: Sections = { complaints: null, historyOfPresentIllness: null, examination: null, recommendations: null };
const draft = {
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
  note: { status: 'Draft', draftVersion: 0, sections: blank, finalizedAtUtc: null, finalizedBy: null, revisions: [] },
};
const finalNote = (sections: Sections) => ({
  ...draft,
  note: {
    status: 'Finalized',
    draftVersion: 1,
    sections,
    finalizedAtUtc: '2026-12-16T06:30:00Z',
    finalizedBy: 'Demo Doctor',
    revisions: [{ number: 1, sections, reason: null, author: 'Demo Doctor', createdAtUtc: '2026-12-16T06:30:00Z' }],
  },
});
const alerts = { [`GET ${base}/patients/p1/medical-alerts`]: { recorded: true, alerts: [{ kind: 'allergy', text: 'Lidocaine' }] } };

describe('Visit screen', () => {
  it('saves the typed text, finalizes on the saved version and then completes the visit', async () => {
    let current: Record<string, unknown> = draft;
    const sent: unknown[] = [];
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: doctor,
      ...alerts,
      [`GET ${base}/encounters/e1`]: () => json(current),
      [`PUT ${base}/encounters/e1/note/draft`]: async (request: Request) => {
        const body = (await request.clone().json()) as { sections: Sections };
        sent.push(['draft', body]);
        current = { ...draft, note: { ...draft.note, draftVersion: 1, sections: body.sections } };
        return json(current);
      },
      [`POST ${base}/encounters/e1/note/finalize`]: async (request: Request) => {
        sent.push(['finalize', await request.clone().json()]);
        current = finalNote({ ...blank, complaints: 'Pain at night' });
        return json(current);
      },
      [`POST ${base}/appointments/a1/complete`]: () => {
        sent.push(['complete']);
        current = { ...current, status: 'Completed', completedAtUtc: '2026-12-16T06:40:00Z' };
        return json({ id: 'a1' });
      },
    });
    await renderApp(`/t/${tenantA}/encounters/e1`);

    expect(await screen.findByRole('note', { name: 'Attention before treatment' })).toHaveTextContent('Allergy: Lidocaine');
    expect(screen.getByRole('button', { name: 'Complete visit' })).toBeDisabled();
    await userEvent.type(screen.getByLabelText('Complaints'), 'Pain at night');
    await userEvent.click(screen.getByRole('button', { name: 'Finalize note' }));

    await waitFor(() =>
      expect(sent).toEqual([
        ['draft', { basedOnVersion: 0, sections: { ...blank, complaints: 'Pain at night' } }],
        ['finalize', { basedOnVersion: 1 }],
      ]),
    );
    expect(await screen.findByTestId('encounter-status')).toHaveTextContent('Final');
    expect(screen.getByText('Pain at night')).toBeInTheDocument();
    expect(screen.queryByLabelText('Complaints')).not.toBeInTheDocument(); // read-only now

    await userEvent.click(screen.getByRole('button', { name: 'Complete visit' }));
    await waitFor(() => expect(sent).toContainEqual(['complete']));
    expect(await screen.findByTestId('encounter-status')).toHaveTextContent('Completed');
    expect(screen.queryByRole('button', { name: 'Complete visit' })).not.toBeInTheDocument();
  });

  it('corrects a final note only with a reason and keeps the earlier text', async () => {
    let amended: unknown;
    const first = finalNote({ ...blank, examination: 'Caries 36' });
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: doctor,
      ...alerts,
      [`GET ${base}/encounters/e1`]: first,
      [`POST ${base}/encounters/e1/note/amend`]: async (request: Request) => {
        amended = await request.clone().json();
        const sections = { ...blank, examination: 'Caries 37' };
        return json({
          ...first,
          note: {
            ...first.note,
            status: 'Amended',
            sections,
            revisions: [{ number: 2, sections, reason: 'Wrong tooth', author: 'Demo Doctor', createdAtUtc: '2026-12-16T07:00:00Z' }, ...first.note.revisions],
          },
        });
      },
    });
    await renderApp(`/t/${tenantA}/encounters/e1`);

    await userEvent.click(await screen.findByRole('button', { name: 'Correct note' }));
    const exam = screen.getByLabelText('Examination');
    await userEvent.clear(exam);
    await userEvent.type(exam, 'Caries 37');
    await userEvent.type(screen.getByLabelText(/Reason for correction/), 'Wrong tooth');
    await userEvent.click(screen.getByRole('button', { name: 'Save correction' }));

    await waitFor(() => expect(amended).toEqual({ reason: 'Wrong tooth', sections: { ...blank, examination: 'Caries 37' } }));
    expect(await screen.findByTestId('encounter-status')).toHaveTextContent('Amended');
    expect(screen.getByText('Note revisions (2)')).toBeInTheDocument();
    expect(screen.getByTestId('note-revisions')).toHaveTextContent('Reason: Wrong tooth');
    expect(screen.getByTestId('note-revisions')).toHaveTextContent('Caries 36');
  });

  it('lets an assistant write a draft but not finalize it', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: assistant,
      ...alerts,
      [`GET ${base}/encounters/e1`]: draft,
    });
    await renderApp(`/t/${tenantA}/encounters/e1`);

    expect(await screen.findByLabelText('Complaints')).not.toHaveAttribute('readonly');
    expect(screen.getByRole('button', { name: 'Save draft' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Finalize note' })).not.toBeInTheDocument();
    expect(screen.getByText('Finalize the clinical note before completing the visit.')).toBeInTheDocument();
  });
});
