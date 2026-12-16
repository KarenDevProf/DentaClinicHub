import { type Browser, expect, type Page, test } from '@playwright/test';
import { resetOtp } from './keycloakAdmin';
import { totp } from './totp';

// Phase 4 acceptance (task 4.7): one visit from arrival to completion, done by two people of "Demo Dental Kentron"
// (fictional dev users from infrastructure/keycloak/realm-dentaclinichub.json, linked by seed-dev).
const receptionist = { email: 'reception.kentron@demo.dentaclinichub.test', password: 'Local-Dev-Password-1' };
const doctor = { email: 'doctor.kentron@demo.dentaclinichub.test', password: 'Local-Dev-Password-1' };
// A 1×1 PNG: enough for the format check, ClamAV and the viewer.
const xray = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');

test.beforeEach(async () => {
  await resetOtp(receptionist.email);
  await resetOtp(doctor.email);
});

async function signIn(browser: Browser, user: { email: string; password: string }) {
  const page = await (await browser.newContext()).newPage();
  await page.goto('/');
  await page.getByRole('link', { name: 'Մուտք' }).click();
  await page.locator('#username').fill(user.email);
  await page.locator('#password').fill(user.password);
  await page.locator('#kc-login').click();
  const secret = await page.locator('#totpSecret').inputValue();
  await page.locator('#totp').fill(totp(secret));
  await page.locator('#userLabel').fill('playwright');
  await page.locator('#kc-totp-settings-form [type=submit]').first().click();
  await expect(page.getByTestId('tenant-name')).toHaveText('Demo Dental Kentron');
  return page;
}

/** A fictional first name that no earlier run created. */
function newFirstName() {
  const upper = 'ԱԲԳԴԵԶԹԻԼԽԿՀՄՆՇՊՌՍՎՏՐՔ';
  const lower = 'աբգդեզթիլխկհմնշոպռսվտրք';
  const pick = (letters: string) => letters[Math.floor(Math.random() * letters.length)] ?? 'ա';
  return pick(upper) + Array.from({ length: 6 }, () => pick(lower)).join('');
}

/** A day 2 to 8 weeks ahead, so repeated runs rarely meet. */
function dayAhead() {
  const day = new Date(Date.now() + (14 + Math.floor(Math.random() * 42)) * 86_400_000);
  return `${day.getFullYear()}-${String(day.getMonth() + 1).padStart(2, '0')}-${String(day.getDate()).padStart(2, '0')}`;
}

async function openVisit(page: Page, date: string, firstName: string) {
  await page.getByRole('navigation').getByRole('link', { name: 'Օրացույց' }).click();
  await expect(page).toHaveURL(/\/calendar$/);
  await page.goto(`${page.url()}?date=${date}`);
  const event = page.getByTestId('calendar').locator('.rbc-event').filter({ hasText: firstName });
  await event.scrollIntoViewIfNeeded();
  await event.click();
  return page.getByTestId('visit-details');
}

async function openPatient(page: Page, firstName: string) {
  await page.getByRole('navigation').getByRole('link', { name: 'Պացիենտներ' }).click();
  await expect(page).toHaveURL(/\/patients/);
  // Roles that may invite patients back land on that list first.
  const all = page.getByRole('link', { name: 'Բոլոր պացիենտները' });
  const search = page.getByLabel('Պացիենտների որոնում');
  await expect(search.or(all).first()).toBeVisible();
  if (await all.isVisible()) await all.click();
  await search.fill(firstName);
  await expect(page.getByTestId('patient-row')).toHaveCount(1);
  await page.getByTestId('patient-row').getByRole('link').click();
  await expect(page.getByTestId('patient-title')).toContainText(firstName);
}

test('reception marks arrival, the doctor runs the whole visit, the reception sees no clinical data', async ({ browser }) => {
  test.setTimeout(300_000);
  const firstName = newFirstName();
  const lastName = 'Կլինիկյան';

  // 1. Reception: a new patient is booked at the nearest free time and arrives.
  const reception = await signIn(browser, receptionist);
  await reception.getByRole('navigation').getByRole('link', { name: 'Օրացույց' }).click();
  await reception.getByRole('button', { name: 'Նոր գրանցում' }).click();
  const booking = reception.getByRole('form', { name: 'Նոր գրանցում' });
  await booking.getByLabel('Գտնել պացիենտին').fill(`${lastName} ${firstName}`);
  await booking.getByRole('button', { name: 'Նոր պացիենտ' }).click();
  await booking.getByLabel(/^Ազգանուն/).fill(lastName);
  await booking.getByLabel(/^Անուն/).fill(firstName);
  await booking.getByRole('button', { name: 'Ստեղծել քարտ' }).click();
  await expect(booking.getByTestId('picked-patient')).toContainText(firstName);
  await booking.getByLabel(/^Ամսաթիվ/).fill(dayAhead());
  await booking.getByLabel(/^Տևողություն/).fill('30');
  await booking.getByRole('button', { name: 'Մոտակա ազատ ժամը' }).click();
  await booking.getByRole('list', { name: 'Ազատ ժամեր' }).getByRole('button').first().click();
  const date = await booking.getByLabel(/^Ամսաթիվ/).inputValue();
  await booking.getByRole('button', { name: 'Գրանցել' }).click();
  await expect(booking).toHaveCount(0);
  const arrival = await openVisit(reception, date, firstName);
  await arrival.getByRole('button', { name: 'Եկել է' }).click();
  await expect(arrival).toContainText('Եկել է');
  await expect(arrival.getByRole('button', { name: 'Սկսել ընդունելությունը' })).toHaveCount(0);

  // 2. Doctor, before the visit: the medical history (an allergy) and a treatment plan for tooth 46, agreed.
  const page = await signIn(browser, doctor);
  await openPatient(page, firstName);
  await page.getByRole('tab', { name: 'Անամնեզ' }).click();
  const medical = page.getByRole('form', { name: 'Բժշկական անամնեզ' });
  await medical.getByLabel('Ալերգիաներ', { exact: true }).fill('Պենիցիլին');
  await medical.getByRole('button', { name: 'Պահպանել նոր տարբերակը' }).click();
  await expect(page.getByTestId('medical-version')).toContainText('Demo Doctor Kentron');
  await page.getByRole('tab', { name: 'Բուժման պլաններ' }).click();
  await page.getByLabel('Պլանի անվանում').fill('Պլան 46');
  await page.getByRole('button', { name: 'Ստեղծել պլան' }).click();
  const plan = page.getByRole('region', { name: 'Պլան 46' });
  const addItem = plan.getByRole('form', { name: 'Ավելացնել կետ' });
  const filling = await addItem.getByRole('option', { name: /^Լուսային պլոմբ ·/ }).getAttribute('value');
  await addItem.getByLabel('Ծառայություն', { exact: true }).selectOption(filling ?? '');
  await addItem.getByLabel('Ատամ', { exact: true }).selectOption('46');
  await addItem.getByLabel('օկլյուզիոն').check();
  await addItem.getByRole('button', { name: 'Ավելացնել կետ' }).click();
  await expect(plan.getByTestId('plan-items')).toContainText('Լուսային պլոմբ · Ատամ 46');
  await plan.getByRole('button', { name: 'Առաջարկել պացիենտին' }).click();
  await plan.getByRole('button', { name: 'Պացիենտը համաձայն է' }).click();
  await expect(plan.getByTestId('plan-status')).toHaveText('Համաձայնեցված');

  // 3. The visit: started from the calendar; the allergy is shown before treatment.
  const visit = await openVisit(page, date, firstName);
  await visit.getByRole('button', { name: 'Սկսել ընդունելությունը' }).click();
  await expect(page).toHaveURL(/\/encounters\//);
  await expect(page.getByRole('note', { name: 'Ուշադրություն բուժումից առաջ' })).toContainText('Պենիցիլին');

  // Tooth state, diagnosis, and the planned filling done: the chart and the plan follow.
  await page.getByRole('button', { name: /^Ատամ 46:/ }).click();
  const tooth = page.getByRole('form', { name: 'Ատամ 46-ի վիճակը' });
  await tooth.getByLabel(/^Կարիես/).check();
  await tooth.getByLabel('օկլյուզիոն').check();
  await tooth.getByRole('button', { name: 'Պահպանել ատամի վիճակը' }).click();
  await expect(page.getByRole('button', { name: 'Ատամ 46: Կարիես (օկլյուզիոն)' })).toBeVisible();
  const diagnosis = page.getByRole('form', { name: 'Ավելացնել ախտորոշում' });
  await diagnosis.getByLabel('Ատամ', { exact: true }).selectOption('46');
  await diagnosis.getByLabel('ՀՄԴ-10 կոդ').selectOption({ label: 'K02.1 Դենտինի կարիես' });
  await diagnosis.getByRole('button', { name: 'Ավելացնել ախտորոշում' }).click();
  await expect(page.getByTestId('diagnosis-list')).toContainText('K02.1 Դենտինի կարիես');
  const procedure = page.getByRole('form', { name: 'Նշել կատարված' });
  const planItem = await procedure.getByRole('option', { name: /^Պլան 46 · 1\. Լուսային պլոմբ/ }).getAttribute('value');
  await procedure.getByLabel('Բուժման պլանի կետ').selectOption(planItem ?? '');
  await procedure.getByRole('button', { name: 'Նշել կատարված' }).click();
  await expect(page.getByTestId('procedure-list')).toContainText('Լուսային պլոմբ · Ատամ 46');
  await expect(page.getByRole('button', { name: 'Ատամ 46: Պլոմբ (օկլյուզիոն)' })).toBeVisible();

  // An X-ray of the visit: held back until ClamAV in the Worker has checked it.
  const upload = page.getByRole('form', { name: 'Վերբեռնել' });
  await upload.getByLabel('Ֆայլ', { exact: true }).setInputFiles({ name: 'after-46.png', mimeType: 'image/png', buffer: xray });
  await upload.getByLabel('Ատամ', { exact: true }).selectOption('46');
  await upload.getByRole('button', { name: 'Վերբեռնել' }).click();
  const file = page.getByTestId('patient-file').filter({ hasText: 'after-46.png' });
  await expect(file).toContainText('ստուգված է', { timeout: 90_000 });

  // The note is finalized, corrected by a revision with a reason, then the visit is completed.
  await page.getByLabel('Գանգատներ').fill('Ցավ 46 ատամի շրջանում');
  await page.getByLabel('Զննում').fill('Կարիես 46');
  await page.getByRole('button', { name: 'Հաստատել գրառումը' }).click();
  await expect(page.getByTestId('encounter-status')).toContainText('Վերջնական');
  await page.getByRole('button', { name: 'Ուղղել գրառումը' }).click();
  await page.getByLabel('Զննում').fill('Միջին կարիես 46');
  await page.getByRole('region', { name: 'Կլինիկական գրառում' }).getByLabel(/^Ուղղման պատճառը/).fill('Ճշգրտված ախտորոշում');
  await page.getByRole('button', { name: 'Պահպանել ուղղումը' }).click();
  await expect(page.getByTestId('encounter-status')).toContainText('Ուղղված');
  await page.getByRole('button', { name: 'Ավարտել ընդունելությունը' }).click();
  await expect(page.getByTestId('encounter-status')).toContainText('Ավարտված');

  // The plan item was done at this visit, so the plan is complete.
  await page.getByRole('link', { name: new RegExp(firstName) }).click();
  await page.getByRole('tab', { name: 'Բուժման պլաններ' }).click();
  await expect(plan.getByTestId('item-status')).toHaveText('Կատարված');
  await expect(plan.getByTestId('plan-status')).toHaveText('Կատարված');
  const patientUrl = new URL(page.url());

  // 4. Reception, same patient: no clinical tabs or warnings, and the API itself refuses clinical data.
  await openPatient(reception, firstName);
  await expect(reception.getByRole('tab', { name: 'Այցեր' })).toBeVisible();
  for (const tab of ['Անամնեզ', 'Ատամնաբանական քարտ', 'Ընդունելություններ', 'Բուժման պլաններ', 'Ֆայլեր']) {
    await expect(reception.getByRole('tab', { name: tab })).toHaveCount(0);
  }
  await expect(reception.getByText('Պենիցիլին')).toHaveCount(0);
  const [, , tenantId, , patientId] = patientUrl.pathname.split('/');
  for (const path of ['medical-history', 'medical-alerts', 'encounters', 'dental-chart', 'treatment-plans', 'files']) {
    const response = await reception.request.get(`/api/v1/tenants/${tenantId ?? ''}/patients/${patientId ?? ''}/${path}`);
    expect(response.status(), path).toBe(403);
  }
});
