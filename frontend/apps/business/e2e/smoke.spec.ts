import { expect, test } from '@playwright/test';
import { resetOtp } from './keycloakAdmin';
import { totp } from './totp';

// Fictional dev user from infrastructure/keycloak/realm-dentaclinichub.json, linked to "Demo Dental Kentron" by seed-dev.
const owner = { email: 'owner.kentron@demo.dentaclinichub.test', password: 'Local-Dev-Password-1' };

test.beforeEach(async () => {
  await resetOtp(owner.email);
});

test('clinic owner signs in with OTP, sees the clinic menu, switches language and signs out', async ({ page }) => {
  // 1. No session: the sign-in page, in Armenian by default.
  await page.goto('/');
  await expect(page.locator('html')).toHaveAttribute('lang', 'hy');
  await page.getByRole('link', { name: 'Մուտք' }).click();

  // 2. Keycloak: password, then mandatory OTP setup (the secret is on the page for "unable to scan").
  await page.locator('#username').fill(owner.email);
  await page.locator('#password').fill(owner.password);
  await page.locator('#kc-login').click();
  const secret = await page.locator('#totpSecret').inputValue();
  await page.locator('#totp').fill(totp(secret));
  await page.locator('#userLabel').fill('playwright');
  await page.locator('#kc-totp-settings-form [type=submit]').first().click();

  // 3. One clinic: the app opens it and the first allowed section.
  await expect(page.getByTestId('tenant-name')).toHaveText('Demo Dental Kentron');
  const menu = page.getByRole('navigation');
  for (const section of ['Օրացույց', 'Պացիենտներ', 'Ֆինանսներ', 'Աշխատակիցներ', 'Կլինիկա', 'Գործողությունների մատյան']) {
    await expect(menu.getByRole('link', { name: section })).toBeVisible();
  }

  // 4. Real data through BFF → API: the staff list of this clinic only.
  await menu.getByRole('link', { name: 'Աշխատակիցներ' }).click();
  await expect(page.getByRole('cell', { name: 'Demo Doctor Kentron' })).toBeVisible();
  await expect(page.getByText('Demo Doctor Arabkir')).toHaveCount(0);

  // Employee and doctor profile (task 2.3): roles in Armenian, specializations from the seed.
  await page.getByRole('link', { name: 'Demo Doctor Kentron' }).click();
  await expect(page.getByRole('checkbox', { name: 'Բժիշկ' })).toBeChecked();
  await expect(page.getByRole('checkbox', { name: 'Էնդոդոնտիա' })).toBeChecked();
  await expect(page.getByLabel('Աշխատանքային հեռախոս')).toHaveValue('+374 10 000001');

  // Doctor schedule (task 2.4): Monday 09:00–18:00 and an external busy block, shown in clinic time.
  await expect(page.getByTestId('shift-day-1').locator('input[type=time]').first()).toHaveValue('09:00');
  await expect(page.getByTestId('shift-day-2')).toContainText('չի աշխատում');
  await expect(page.getByTestId('time-off').first()).toContainText('Արտաքին զբաղվածություն');

  // Patients (task 3.1): Armenian names are found when typed in Latin or Cyrillic.
  await menu.getByRole('link', { name: 'Պացիենտներ' }).click();

  // Recall (task 3.9): the seeded cleaning 7 months ago puts Lilit on the "time to invite" list; a contact mark is kept.
  await page.getByRole('link', { name: 'Ժամանակն է հրավիրել' }).click();
  const recall = page.getByTestId('recall-row').filter({ hasText: 'Փորձնական Լիլիթ' });
  await expect(recall).toContainText('Պրոֆեսիոնալ մաքրում');
  await recall.getByLabel('Նշում').fill('Կզանգի երկուշաբթի');
  await recall.getByRole('button', { name: 'Կապ հաստատվեց' }).click();
  await expect(recall).toContainText('Կապ է հաստատվել');
  await expect(recall).toContainText('Կզանգի երկուշաբթի');
  await page.getByRole('link', { name: 'Բոլոր պացիենտները' }).click();

  // Import (task 3.10): a new (fictional) patient is created, the demo patient written in Latin is a duplicate.
  // The birth date differs per run, so the smoke test can run again on the same database.
  const born = new Date(Date.UTC(1950, 0, 1) + Math.floor(Math.random() * 18_000) * 86_400_000);
  const bornText = `${String(born.getUTCDate()).padStart(2, '0')}.${String(born.getUTCMonth() + 1).padStart(2, '0')}.${born.getUTCFullYear()}`;
  await page.getByRole('link', { name: 'Ներմուծում Excel/CSV-ից' }).click();
  await page.getByLabel('Ֆայլ').setInputFiles({
    name: 'old-list.csv',
    mimeType: 'text/csv',
    buffer: Buffer.from(`Фамилия;Имя;Дата рождения\nՆերմուծյան;Գոհար;${bornText}\nDemoyan;Anna;12.04.1988\n`),
  });
  await page.getByRole('button', { name: 'Բեռնել և ստուգել' }).click();
  const imported = page.getByTestId('import-row');
  await expect(imported.nth(0)).toContainText('Պատրաստ');
  await expect(imported.nth(1)).toContainText('Կրկնօրինակ');
  await expect(imported.nth(1)).toContainText('Դեմոյան Աննա');
  await page.getByRole('button', { name: 'Ներմուծել (1)' }).click();
  await expect(page.getByTestId('import-summary')).toContainText('Ստեղծված՝ 1 / 2 տող');
  await page.getByRole('link', { name: 'Բոլոր պացիենտները' }).click();

  const search = page.getByLabel('Պացիենտների որոնում');
  await search.fill('Demoyan');
  await expect(page.getByTestId('patient-row')).toHaveCount(2);
  await search.fill('Демоян Анна');
  await expect(page.getByTestId('patient-row')).toHaveCount(1);
  await page.getByTestId('patient-row').getByRole('link').click();
  await expect(page.getByTestId('patient-title')).toContainText('Դեմոյան Աննա');

  // Card sections (task 3.2): consent status, a note and the activity log.
  await expect(page.getByTestId('patient-status')).toContainText('Տվյալների մշակման համաձայնությունը առկա է');
  await page.getByRole('tab', { name: 'Նշումներ' }).click();
  await expect(page.getByTestId('note').first()).toBeVisible();
  await page.getByLabel('Նոր նշում').fill('Զանգահարել այցից մեկ օր առաջ');
  await page.getByRole('button', { name: 'Ավելացնել նշում' }).click();
  await expect(page.getByTestId('note').first()).toContainText('Զանգահարել այցից մեկ օր առաջ');
  await page.getByRole('tab', { name: 'Գործողություններ' }).click();
  await expect(page.getByTestId('activity-row').first()).toContainText('Նշում');

  // Medical history (task 4.1): a new version with an allergy; the warning shows above every tab of the card.
  await page.getByRole('tab', { name: 'Անամնեզ' }).click();
  const medical = page.getByRole('form', { name: 'Բժշկական անամնեզ' });
  await expect(page.getByTestId('medical-version')).toBeVisible();
  await medical.getByLabel('Ալերգիաներ', { exact: true }).fill('Լիդոկաին');
  await medical.getByRole('button', { name: 'Պահպանել նոր տարբերակը' }).click();
  await expect(page.getByTestId('medical-version')).toContainText('Demo Owner Kentron');
  await expect(page.getByRole('note', { name: 'Ուշադրություն բուժումից առաջ' })).toContainText('Ալերգիա: Լիդոկաին');
  await page.getByRole('tab', { name: 'Նշումներ' }).click();
  await expect(page.getByTestId('medical-alerts')).toContainText('Լիդոկաին');

  // Booking (task 3.3): the first free half hour of the doctor's Mon/Wed/Fri mornings; the same time again is refused.
  await page.getByRole('tab', { name: 'Այցեր' }).click();
  const booking = page.getByRole('form', { name: 'Գրանցել այցի' });
  await expect(booking.getByLabel('Բժիշկ', { exact: true })).not.toHaveValue('');
  await booking.getByLabel(/^Տևողություն/).fill('30');
  const yerevanToday = new Date(Date.now() + 4 * 3600_000);
  const workDays = Array.from({ length: 30 }, (_, i) => new Date(yerevanToday.getTime() + (i + 1) * 86_400_000))
    .filter((d) => [1, 3, 5].includes(d.getUTCDay()))
    .map((d) => d.toISOString().slice(0, 10));
  let booked: { date: string; time: string } | undefined;
  for (const date of workDays) {
    for (const time of ['09:00', '09:30', '10:00', '10:30', '11:00', '11:30', '12:00', '12:30']) {
      await booking.getByLabel(/^Ամսաթիվ/).fill(date);
      await booking.getByLabel(/^Ժամ/).fill(time);
      await booking.getByLabel(/^Տևողություն/).fill('30');
      await booking.getByRole('button', { name: 'Գրանցել' }).click();
      const outcome = page.getByRole('status').filter({ hasText: 'Գրանցված է' }).or(booking.getByRole('alert'));
      await expect(outcome).toBeVisible();
      if (await page.getByRole('status').filter({ hasText: 'Գրանցված է' }).isVisible()) {
        booked = { date, time };
        break;
      }
    }
    if (booked) break;
  }
  expect(booked).toBeDefined();
  await expect(page.getByTestId('appointment').first()).toBeVisible();
  await booking.getByLabel(/^Ժամ/).fill(booked?.time ?? '');
  await booking.getByLabel(/^Տևողություն/).fill('30');
  await booking.getByRole('button', { name: 'Գրանցել' }).click();
  await expect(booking.getByRole('alert')).toContainText('արդեն զբաղված է');

  // Lifecycle (task 3.4): confirm, then cancel with a reason; the time becomes free again for the next run.
  const visitRow = page.getByTestId('appointment').filter({ hasText: booked?.time ?? '' }).filter({ hasText: 'Նախատեսված' }).first();
  await visitRow.getByRole('button', { name: 'Հաստատել' }).click();
  const confirmedRow = page.getByTestId('appointment').filter({ hasText: booked?.time ?? '' }).filter({ hasText: 'Հաստատված' }).first();
  await expect(confirmedRow).toBeVisible();
  await confirmedRow.getByRole('button', { name: 'Չեղարկել', exact: true }).click();
  await confirmedRow.getByLabel(/^Չեղարկման պատճառ/).fill('Պացիենտը հիվանդ է');
  await confirmedRow.getByRole('button', { name: 'Չեղարկել այցը' }).click();
  await expect(page.getByTestId('appointment').filter({ hasText: 'Պացիենտը հիվանդ է' }).first()).toContainText('Չեղարկված');

  // Calendar (task 3.5): the freed time is booked again from a click on the grid, then shows on the chair's column.
  await menu.getByRole('link', { name: 'Օրացույց' }).click();
  await expect(page).toHaveURL(/\/calendar$/);
  await page.goto(`${page.url()}?date=${booked?.date ?? ''}`);
  // The events layer covers the slots, so click by position: the last open quarter hour of the first chair
  // (runs book mornings only, so it is free).
  const openSlot = page.locator('.rbc-day-slot').first().locator('.rbc-time-slot:not(.dch-slot-closed)').last();
  await openSlot.scrollIntoViewIfNeeded();
  const slotBox = await openSlot.boundingBox();
  await page.mouse.click((slotBox?.x ?? 0) + 10, (slotBox?.y ?? 0) + (slotBox?.height ?? 0) / 2);
  const calendarBooking = page.getByRole('form', { name: 'Նոր գրանցում' });
  await expect(calendarBooking.getByLabel(/^Ամսաթիվ/)).toHaveValue(booked?.date ?? '');
  await calendarBooking.getByLabel('Գտնել պացիենտին').fill('Demoyan Anna');
  await calendarBooking.getByRole('button', { name: /Դեմոյան Աննա/ }).click();
  await calendarBooking.getByLabel('Ժամ').fill(booked?.time ?? '');
  await calendarBooking.getByLabel(/^Տևողություն/).fill('30');
  await calendarBooking.getByRole('button', { name: 'Գրանցել' }).click();
  await expect(calendarBooking).toHaveCount(0);
  await expect(page.getByTestId('calendar').getByText('Դեմոյան Աննա').first()).toBeVisible();

  // Calendar actions (task 3.6): drag the visit to the second chair, then confirm it in its card.
  const firstChair = page.locator('.rbc-day-slot').nth(0);
  const secondChair = page.locator('.rbc-day-slot').nth(1);
  const dragged = firstChair.locator('.rbc-event').filter({ hasText: `${booked?.time ?? ''} –` }).filter({ hasText: 'Դեմոյան Աննա' });
  await dragged.scrollIntoViewIfNeeded();
  const from = await dragged.boundingBox();
  const to = await secondChair.boundingBox();
  await page.mouse.move((from?.x ?? 0) + 20, (from?.y ?? 0) + 3);
  await page.mouse.down();
  // Drop a little lower than the grab point: the target slot is the one under the event's new top edge, and an
  // exact boundary can round to the slot above. 40% of a quarter hour (the visit is 30 min) keeps the same time.
  await page.mouse.move((to?.x ?? 0) + 40, (from?.y ?? 0) + 3 + ((from?.height ?? 0) / 2) * 0.4, { steps: 12 });
  await page.mouse.up();
  const moved = secondChair.locator('.rbc-event').filter({ hasText: `${booked?.time ?? ''} –` });
  await expect(moved).toBeVisible();
  await moved.click();
  const card = page.getByTestId('visit-details');
  await expect(card).toContainText('Բազկաթոռ 2');
  await card.getByRole('button', { name: 'Հաստատել' }).click();
  await expect(card).toContainText('Հաստատված');
  await expect(page.getByTestId('print-row').filter({ hasText: new RegExp(`^${booked?.time ?? ''}–`) })).toHaveCount(1);

  // The doctor's visit (task 4.2): arrival, "Start visit" opens the visit screen with the allergy warning; the note is
  // finalized, corrected with a reason, and only then the visit is completed.
  await card.getByRole('button', { name: 'Եկել է' }).click();
  await card.getByRole('button', { name: 'Սկսել ընդունելությունը' }).click();
  await expect(page).toHaveURL(/\/encounters\//);
  await expect(page.getByRole('note', { name: 'Ուշադրություն բուժումից առաջ' })).toContainText('Լիդոկաին');
  await expect(page.getByRole('button', { name: 'Ավարտել ընդունելությունը' })).toBeDisabled();
  // Dental chart at the visit (task 4.3): caries on the occlusal surface of 36, read back in words.
  await page.getByRole('button', { name: /^Ատամ 36:/ }).click();
  const tooth = page.getByRole('form', { name: 'Ատամ 36-ի վիճակը' });
  await tooth.getByLabel(/^Կարիես/).check();
  await tooth.getByLabel('օկլյուզիոն').check();
  await tooth.getByRole('button', { name: 'Պահպանել ատամի վիճակը' }).click();
  await expect(page.getByRole('button', { name: 'Ատամ 36: Կարիես (օկլյուզիոն)' })).toBeVisible();
  // Diagnosis and a done filling (task 4.4): the filling replaces the caries on that surface in the chart.
  const diagnosisForm = page.getByRole('form', { name: 'Ավելացնել ախտորոշում' });
  await diagnosisForm.getByLabel('Ատամ', { exact: true }).selectOption('36');
  await diagnosisForm.getByLabel('ՀՄԴ-10 կոդ').selectOption({ label: 'K02.1 Դենտինի կարիես' });
  await diagnosisForm.getByRole('button', { name: 'Ավելացնել ախտորոշում' }).click();
  await expect(page.getByTestId('diagnosis-list')).toContainText('K02.1 Դենտինի կարիես');
  const procedureForm = page.getByRole('form', { name: 'Նշել կատարված' });
  await procedureForm.getByLabel('Ծառայություն գնացուցակից').selectOption({ label: 'Լուսային պլոմբ' });
  await procedureForm.getByLabel('Ատամ', { exact: true }).selectOption('36');
  await procedureForm.getByLabel('օկլյուզիոն').check();
  await procedureForm.getByRole('button', { name: 'Նշել կատարված' }).click();
  await expect(page.getByTestId('procedure-list')).toContainText('Լուսային պլոմբ · Ատամ 36');
  await expect(page.getByRole('button', { name: 'Ատամ 36: Պլոմբ (օկլյուզիոն)' })).toBeVisible();
  await page.getByRole('button', { name: 'Քարտը ընդունելությունից առաջ/հետո' }).click();
  await expect(page.getByTestId('chart-changes')).toContainText('Պլոմբ (օկլյուզիոն)');
  await page.getByLabel('Գանգատներ').fill('Ցավ 36 ատամի շրջանում');
  await page.getByLabel('Զննում').fill('Կարիես 36');
  await page.getByRole('button', { name: 'Հաստատել գրառումը' }).click();
  await expect(page.getByTestId('encounter-status')).toContainText('Վերջնական');
  await page.getByRole('button', { name: 'Ուղղել գրառումը' }).click();
  await page.getByLabel('Զննում').fill('Կարիես 37');
  await page.getByRole('region', { name: 'Կլինիկական գրառում' }).getByLabel(/^Ուղղման պատճառը/).fill('Սխալ ատամ');
  await page.getByRole('button', { name: 'Պահպանել ուղղումը' }).click();
  await expect(page.getByTestId('encounter-status')).toContainText('Ուղղված');
  await expect(page.getByRole('region', { name: 'Կլինիկական գրառում' })).toContainText('Կարիես 37');
  await page.getByRole('button', { name: 'Ավարտել ընդունելությունը' }).click();
  await expect(page.getByTestId('encounter-status')).toContainText('Ավարտված');
  await page.getByRole('link', { name: /Դեմոյան Աննա/ }).click();
  await expect(page.getByTestId('encounter-list')).toContainText('Ավարտված · Ուղղված');
  // Treatment plan (task 4.5): an item with the price list's price, proposed, approved, then booked through free times.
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
  await expect(plan.getByTestId('plan-items')).toContainText('Լուսային պլոմբ · Ատամ 46 (օկլյուզիոն)');
  await plan.getByRole('button', { name: 'Առաջարկել պացիենտին' }).click();
  await plan.getByRole('button', { name: 'Պացիենտը համաձայն է' }).click();
  await expect(plan.getByTestId('plan-status')).toHaveText('Համաձայնեցված');
  await plan.getByTestId('plan-item').getByRole('button', { name: 'Գրանցել' }).click();
  await plan.getByRole('button', { name: 'Մոտակա ազատ ժամը' }).click();
  await plan.getByRole('list', { name: 'Ազատ ժամեր' }).getByRole('button').first().click();
  await expect(plan.getByTestId('item-status')).toHaveText('Գրանցված');
  await expect(plan.getByTestId('plan-status')).toHaveText('Ընթացքում');
  // Files (task 4.6): an X-ray of tooth 46 is uploaded, held back until ClamAV in the Worker has checked it, then viewed.
  await page.getByRole('tab', { name: 'Ֆայլեր' }).click();
  const upload = page.getByRole('form', { name: 'Վերբեռնել' });
  await upload.getByLabel('Ֆայլ', { exact: true }).setInputFiles({
    name: 'xray-46.png',
    mimeType: 'image/png',
    buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64'),
  });
  await upload.getByLabel('Ատամ', { exact: true }).selectOption('46');
  await upload.getByRole('button', { name: 'Վերբեռնել' }).click();
  const xray = page.getByTestId('patient-file').filter({ hasText: 'xray-46.png' });
  await expect(xray).toContainText('ստուգված է', { timeout: 90_000 });
  await xray.getByRole('button', { name: 'Դիտել' }).click();
  const shown = page.getByRole('region', { name: 'Դիտում' }).getByRole('img');
  await expect.poll(() => shown.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBe(1);
  await menu.getByRole('link', { name: 'Օրացույց' }).click();

  // Free time (task 3.7): the server suggests the nearest free start, the form takes it and the booking goes through.
  await page.getByRole('button', { name: 'Նոր գրանցում' }).click();
  const quick = page.getByRole('form', { name: 'Նոր գրանցում' });
  await quick.getByLabel('Գտնել պացիենտին').fill('Demoyan Anna');
  await quick.getByRole('button', { name: /Դեմոյան Աննա/ }).click();
  await quick.getByLabel(/^Տևողություն/).fill('30');
  await quick.getByRole('button', { name: 'Մոտակա ազատ ժամը' }).click();
  await quick.getByRole('list', { name: 'Ազատ ժամեր' }).getByRole('button').first().click();
  await quick.getByRole('button', { name: 'Գրանցել' }).click();
  await expect(quick).toHaveCount(0);


  // Import of future appointments (task 3.11): one row, booked through the Booking Engine. A Wednesday (the doctor's
  // day) 10–60 weeks ahead at a random half hour, so the smoke test can run again on the same database.
  const visit = new Date();
  visit.setDate(visit.getDate() + ((3 - visit.getDay() + 7) % 7 || 7) + 7 * (10 + Math.floor(Math.random() * 50)));
  const visitDate = `${visit.getFullYear()}-${String(visit.getMonth() + 1).padStart(2, '0')}-${String(visit.getDate()).padStart(2, '0')}`;
  const visitTime = ['14:30', '15:00', '15:30', '16:00', '16:30'][Math.floor(Math.random() * 5)] ?? '15:00';
  await page.getByRole('link', { name: 'Ներմուծում Excel/CSV-ից' }).click();
  await page.getByLabel('Ֆայլ').setInputFiles({
    name: 'future-visits.csv',
    mimeType: 'text/csv',
    buffer: Buffer.from(`Дата;Время;Врач;Кресло;Номер карты;Длительность (мин)\n${visitDate};${visitTime};Demo Doctor Kentron;Բազկաթոռ 3;1;30\n`),
  });
  await page.getByRole('button', { name: 'Բեռնել և ստուգել' }).click();
  await expect(page.getByTestId('import-row')).toContainText('Պատրաստ');
  await page.getByRole('button', { name: 'Ներմուծել (1)' }).click();
  await expect(page.getByTestId('import-summary')).toContainText('Ստեղծված՝ 1 / 1 տող');

  // 5. Clinic settings (task 2.1): save details, see the branch with its opening hours.
  await menu.getByRole('link', { name: 'Կլինիկա' }).click();
  await page.getByLabel('ՀՎՀՀ').fill('01234567');
  await page.getByRole('button', { name: 'Պահպանել' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Պահպանված է' })).toBeVisible();
  await page.getByRole('link', { name: 'Մասնաճյուղեր' }).click();
  await expect(page.getByRole('main').getByRole('link', { name: /Demo Dental Kentron/ })).toContainText('09:00–13:00');

  // Rooms and chairs of the branch (task 2.2).
  await page.getByRole('main').getByRole('link', { name: /Demo Dental Kentron/ }).click();
  await expect(page.getByTestId('room').first()).toContainText('Բազկաթոռ 1');

  // Services and prices (task 2.5): the seeded catalog with prices in AMD.
  await page.getByRole('link', { name: 'Ծառայություններ և գներ' }).click();
  await expect(page.getByTestId('service-row').filter({ hasText: 'Լուսային պլոմբ' })).toContainText('20');

  // 6. Language switch.
  await page.getByLabel('Լեզու').selectOption('ru');
  await expect(menu.getByRole('link', { name: 'Сотрудники' })).toBeVisible();
  await page.getByLabel('Язык').selectOption('hy');

  // 7. Sign out ends the BFF session.
  await page.getByRole('button', { name: 'Ելք' }).click();
  await expect(page.getByRole('link', { name: 'Մուտք' })).toBeVisible();
  const user = await page.request.get('/bff/user');
  expect(user.status()).toBe(401);
});
