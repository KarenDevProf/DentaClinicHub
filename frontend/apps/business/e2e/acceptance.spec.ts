import { expect, type Page, test } from '@playwright/test';
import { resetOtp } from './keycloakAdmin';
import { totp } from './totp';

// Phase 3 acceptance (task 3.12): the receptionist's day. Fictional dev user from
// infrastructure/keycloak/realm-dentaclinichub.json, a Receptionist of "Demo Dental Kentron" after seed-dev.
const receptionist = { email: 'reception.kentron@demo.dentaclinichub.test', password: 'Local-Dev-Password-1' };

test.beforeEach(async () => {
  await resetOtp(receptionist.email);
});

async function signIn(page: Page) {
  await page.goto('/');
  await page.getByRole('link', { name: 'Մուտք' }).click();
  await page.locator('#username').fill(receptionist.email);
  await page.locator('#password').fill(receptionist.password);
  await page.locator('#kc-login').click();
  const secret = await page.locator('#totpSecret').inputValue();
  await page.locator('#totp').fill(totp(secret));
  await page.locator('#userLabel').fill('playwright');
  await page.locator('#kc-totp-settings-form [type=submit]').first().click();
  await expect(page.getByTestId('tenant-name')).toHaveText('Demo Dental Kentron');
}

/** A fictional first name that no earlier run created, so the search really finds nobody. */
function newFirstName() {
  const upper = 'ԱԲԳԴԵԶԹԻԼԽԿՀՄՆՇՊՌՍՎՏՐՔ';
  const lower = 'աբգդեզթիլխկհմնշոպռսվտրք';
  const pick = (letters: string) => letters[Math.floor(Math.random() * letters.length)] ?? 'ա';
  return pick(upper) + Array.from({ length: 6 }, () => pick(lower)).join('');
}

/** A day 2 to 8 weeks ahead: later times of the day are still free to move to, and repeated runs rarely meet. */
function dayAhead() {
  const day = new Date(Date.now() + (14 + Math.floor(Math.random() * 42)) * 86_400_000);
  return `${day.getFullYear()}-${String(day.getMonth() + 1).padStart(2, '0')}-${String(day.getDate()).padStart(2, '0')}`;
}

/**
 * Books the nearest free time on or after a day from the calendar's "New visit" form and returns the date and time
 * it took.
 */
async function bookNearestFree(page: Page, patientSearch: string, patientName: string) {
  await page.getByRole('button', { name: 'Նոր գրանցում' }).click();
  const form = page.getByRole('form', { name: 'Նոր գրանցում' });
  await form.getByLabel('Գտնել պացիենտին').fill(patientSearch);
  await form.getByRole('button', { name: new RegExp(patientName) }).click();
  await form.getByLabel(/^Ամսաթիվ/).fill(dayAhead());
  await form.getByLabel(/^Տևողություն/).fill('30');
  await form.getByRole('button', { name: 'Մոտակա ազատ ժամը' }).click();
  await form.getByRole('list', { name: 'Ազատ ժամեր' }).getByRole('button').first().click();
  const date = await form.getByLabel(/^Ամսաթիվ/).inputValue();
  const time = await form.getByLabel('Ժամ', { exact: true }).inputValue();
  await form.getByRole('button', { name: 'Գրանցել' }).click();
  await expect(form).toHaveCount(0);
  return { date, time };
}

const plusMinutes = (time: string, minutes: number) => {
  const [h, m] = time.split(':').map(Number);
  const total = (h ?? 0) * 60 + (m ?? 0) + minutes;
  return `${String(Math.floor(total / 60)).padStart(2, '0')}:${String(total % 60).padStart(2, '0')}`;
};

test('receptionist finds or creates a patient, books, moves, marks arrival, no-show and cancellation, prints the day', async ({ page }) => {
  await signIn(page);
  const menu = page.getByRole('navigation');
  await menu.getByRole('link', { name: 'Օրացույց' }).click();
  await expect(page).toHaveURL(/\/calendar$/);
  const calendarUrl = page.url();

  // 1. A caller who is not in the clinic yet: the search finds nobody, the receptionist creates the card in the form.
  const firstName = newFirstName();
  const lastName = 'Ընդունարանյան';
  await page.getByRole('button', { name: 'Նոր գրանցում' }).click();
  const form = page.getByRole('form', { name: 'Նոր գրանցում' });
  await form.getByLabel('Գտնել պացիենտին').fill(`${lastName} ${firstName}`);
  await expect(form.getByRole('list', { name: 'Գտնված պացիենտներ' })).toContainText('Ոչ ոք չի գտնվել');
  await form.getByRole('button', { name: 'Նոր պացիենտ' }).click();
  await form.getByLabel(/^Ազգանուն/).fill(lastName);
  await form.getByLabel(/^Անուն/).fill(firstName);
  await form.getByLabel('Հեռախոս').fill('+374 98 000404');
  await form.getByRole('button', { name: 'Ստեղծել քարտ' }).click();
  await expect(form.getByTestId('picked-patient')).toContainText(`${lastName} ${firstName}`);
  await form.getByRole('button', { name: 'Չեղարկել' }).first().click();
  await expect(form).toHaveCount(0);

  // 2. The same caller again: now the search finds the card, and the visit is booked at the nearest free time the
  // server suggests.
  const visit = await bookNearestFree(page, `${lastName} ${firstName}`, `${lastName} ${firstName}`);

  // 3. The day of the visit: the visit is on the grid; the receptionist moves it to another free time the same day
  // (a busy or closed time is refused with an explanation, then the next one is tried).
  await page.goto(`${calendarUrl}?date=${visit.date}`);
  const event = page.getByTestId('calendar').locator('.rbc-event').filter({ hasText: firstName });
  await expect(event).toHaveCount(1);
  await event.scrollIntoViewIfNeeded();
  await event.click();
  const card = page.getByTestId('visit-details');
  await expect(card).toContainText(visit.time);
  let movedTo: string | undefined;
  for (const minutes of [30, 60, 90, 120, 150, 180, -30, -60, -90, -120]) {
    const time = plusMinutes(visit.time, minutes);
    if (time < '07:00' || time > '20:00') continue;
    if (!(await card.getByLabel('Նոր ամսաթիվ').isVisible())) {
      await card.getByRole('button', { name: 'Տեղափոխել', exact: true }).click();
    }
    await card.getByLabel('Նոր ամսաթիվ').fill(visit.date);
    await card.getByLabel('Նոր ժամ').fill(time);
    const answer = page.waitForResponse((r) => r.url().endsWith('/reschedule'));
    await card.getByRole('button', { name: 'Տեղափոխել այստեղ' }).click();
    if ((await answer).ok()) {
      movedTo = time;
      break;
    }
    // A busy time is explained in words and the visit stays where it was.
    await expect(card.getByRole('alert')).toBeVisible();
  }
  expect(movedTo).toBeDefined();
  await expect(card).toContainText(movedTo ?? '');

  // 4. The patient comes: arrival.
  await card.getByRole('button', { name: 'Եկել է' }).click();
  await expect(card).toContainText('Եկել է');
  await expect(card.getByRole('button', { name: 'Եկել է' })).toHaveCount(0);

  // 5. Printing the day: the paper schedule lists the visit at its new time with its status.
  await page.evaluate(() => {
    (window as unknown as { printed: boolean }).printed = false;
    window.print = () => {
      (window as unknown as { printed: boolean }).printed = true;
    };
  });
  await page.getByRole('button', { name: 'Տպել օրը' }).click();
  expect(await page.evaluate(() => (window as unknown as { printed: boolean }).printed)).toBe(true);
  await page.emulateMedia({ media: 'print' });
  const paper = page.getByTestId('print-day');
  await expect(paper).toBeVisible();
  await expect(page.getByTestId('calendar')).toBeHidden();
  await expect(paper.getByTestId('print-row').filter({ hasText: firstName })).toContainText(`${movedTo ?? ''}–`);
  await expect(paper.getByTestId('print-row').filter({ hasText: firstName })).toContainText('Եկել է');
  await page.emulateMedia({ media: 'screen' });

  // 6. A second visit for the same patient, then the patient calls to cancel it: a reason is required and kept.
  await page.goto(calendarUrl);
  await bookNearestFree(page, firstName, `${lastName} ${firstName}`);
  await menu.getByRole('link', { name: 'Պացիենտներ' }).click();
  await page.getByLabel('Պացիենտների որոնում').fill(firstName);
  await expect(page.getByTestId('patient-row')).toHaveCount(1);
  await page.getByTestId('patient-row').getByRole('link').click();
  await page.getByRole('tab', { name: 'Այցեր' }).click();
  const planned = page.getByTestId('appointment').filter({ hasText: 'Նախատեսված' });
  await expect(planned).toHaveCount(1);
  await planned.getByRole('button', { name: 'Չեղարկել', exact: true }).click();
  await planned.getByLabel(/^Չեղարկման պատճառ/).fill('Պացիենտը մեկնում է');
  await planned.getByRole('button', { name: 'Չեղարկել այցը' }).click();
  await expect(page.getByTestId('appointment').filter({ hasText: 'Պացիենտը մեկնում է' })).toContainText('Չեղարկված');
  await expect(page.getByTestId('appointment').filter({ hasText: 'Եկել է' })).toHaveCount(1);

  // 7. Yesterday's patient who did not come (seed-dev): after the start time the receptionist marks a no-show.
  await menu.getByRole('link', { name: 'Պացիենտներ' }).click();
  await page.getByLabel('Պացիենտների որոնում').fill('Spasyan');
  await expect(page.getByTestId('patient-row')).toHaveCount(1);
  await page.getByTestId('patient-row').getByRole('link', { name: 'Սպասյան Գևորգ' }).click();
  await page.getByRole('tab', { name: 'Այցեր' }).click();
  const missed = page.getByTestId('appointment').filter({ hasText: 'Նախատեսված' });
  await expect(missed.first()).toBeVisible();
  const before = await missed.count();
  await missed.first().getByRole('button', { name: 'Չի եկել' }).click();
  await expect(missed).toHaveCount(before - 1);
  // The marked visit has no buttons left, so its only "Չի եկել" is the status.
  const marked = page.getByTestId('appointment').filter({ hasNotText: 'Նախատեսված' });
  await expect(marked.first()).toContainText('Չի եկել');
  await expect(marked.first().getByRole('button', { name: 'Չի եկել' })).toHaveCount(0);

  // The receptionist has no clinical steps, no medical history and no finance section.
  await expect(page.getByRole('tab', { name: 'Անամնեզ' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Սկսել ընդունելությունը' })).toHaveCount(0);
  await expect(menu.getByRole('link', { name: 'Ֆինանսներ' })).toHaveCount(0);
});
