import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import { setupLinkFor } from './mailpit';
import { totp } from './totp';

// Phase 2 acceptance (ROADMAP task 2.6): a new owner gets the invitation email and sets up the clinic from scratch,
// without a developer. The clinic and the owner are fictional and new on every run.
const repoRoot = fileURLToPath(new URL('../../../..', import.meta.url));
const stamp = Date.now().toString(36);
const clinic = `E2E Dental ${stamp}`;
const owner = {
  email: `owner.${stamp}@e2e.dentaclinichub.test`,
  name: 'E2E Owner',
  password: 'E2e-Setup-Password-1',
};

/** The platform operator's step: `tenants create` (README) creates the clinic and sends the setup email. */
function createClinic() {
  // COMPOSE_FILE from the environment is honoured, so a local override file works too.
  execFileSync('docker', ['compose', 'run', '--rm', '-T', 'api', 'tenants', 'create', clinic, owner.email, owner.name], {
    cwd: repoRoot,
    stdio: 'pipe',
    timeout: 120_000,
  });
}

/** A fresh TOTP code: Keycloak does not accept the same code twice. */
async function nextCode(page: Page, secret: string): Promise<string> {
  const period = Math.floor(Date.now() / 30_000);
  await page.waitForTimeout((period + 1) * 30_000 - Date.now() + 500);
  return totp(secret);
}

async function backHome(page: Page) {
  await page.getByTestId('tenant-name').click();
  await expect(page.getByRole('heading', { name: 'First clinic setup' })).toBeVisible();
}

async function fillIn(page: Page, step: string) {
  await page.getByTestId(`setup-step-${step}`).getByRole('link', { name: 'Fill in' }).click();
}

const step = (page: Page, key: string) => page.getByTestId(`setup-step-${key}`);

test('a new owner sets up the clinic from the invitation email without help', async ({ page }) => {
  test.setTimeout(240_000);
  createClinic();

  // 1. Invitation email → Keycloak: own password and mandatory OTP (the secret is on the page for "unable to scan").
  // Keycloak decides the order of the required actions, so handle whichever page comes next.
  await page.goto(await setupLinkFor(owner.email));
  const proceed = page.getByRole('link', { name: /Click here to proceed/ });
  const newPassword = page.locator('#password-new');
  const otpCode = page.locator('#totp');
  const done = page.getByRole('heading', { name: /account has been updated/i });
  let secret = '';
  for (let i = 0; i < 6 && !(await done.isVisible()); i++) {
    await expect(proceed.or(newPassword).or(otpCode).or(done)).toBeVisible();
    if (await proceed.isVisible()) {
      await proceed.click();
    } else if (await newPassword.isVisible()) {
      await newPassword.fill(owner.password);
      await page.locator('#password-confirm').fill(owner.password);
      await page.locator('[type=submit]').first().click();
      await expect(newPassword).toHaveCount(0);
    } else if (await otpCode.isVisible()) {
      secret = await page.locator('#totpSecret').inputValue();
      await otpCode.fill(totp(secret));
      await page.locator('#userLabel').fill('playwright');
      await page.locator('#kc-totp-settings-form [type=submit]').first().click();
      await expect(otpCode).toHaveCount(0);
    }
  }
  await expect(done).toBeVisible();
  expect(secret).not.toBe('');

  // 2. Sign in to the app with the new password and an authenticator code.
  await page.goto('/');
  await page.getByRole('link', { name: 'Մուտք' }).click();
  await page.locator('#username').fill(owner.email);
  await page.locator('#password').fill(owner.password);
  await page.locator('#kc-login').click();
  await page.locator('#otp').fill(await nextCode(page, secret));
  await page.locator('#kc-login').click();

  // 3. The only clinic opens on the first-setup checklist; everything is still to do.
  await expect(page.getByTestId('tenant-name')).toHaveText(clinic);
  await page.getByLabel('Լեզու').selectOption('en');
  await expect(page.getByRole('heading', { name: 'First clinic setup' })).toBeVisible();
  await expect(page.getByText('0 of 6 done')).toBeVisible();

  // 4. Legal details.
  await fillIn(page, 'clinicDetails');
  await page.getByLabel('Legal name').fill(`${clinic} LLC`);
  await page.getByLabel('Taxpayer number (TIN)').fill('01234567');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Saved' })).toBeVisible();
  await backHome(page);
  await expect(step(page, 'clinicDetails')).toHaveAttribute('data-done', 'true');

  // 5. Opening hours Monday–Friday 09:00–18:00, then a room with a chair in the same branch.
  await fillIn(page, 'branchHours');
  await page.getByRole('main').getByRole('link', { name: new RegExp(clinic) }).click();
  for (const day of [1, 2, 3, 4, 5]) {
    await page.getByTestId(`day-${day}`).getByRole('button', { name: 'Open this day' }).click();
  }
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Saved' })).toBeVisible();
  await page.getByLabel('New room name').fill('Cabinet 1');
  await page.getByLabel('New room name').press('Enter');
  await page.getByLabel('New chair in Cabinet 1').fill('Chair 1');
  await page.getByLabel('New chair in Cabinet 1').press('Enter');
  await expect(page.getByTestId('room').first()).toContainText('Chair 1');
  await backHome(page);
  await expect(step(page, 'branchHours')).toHaveAttribute('data-done', 'true');
  await expect(step(page, 'chairs')).toHaveAttribute('data-done', 'true');

  // 6. A small clinic: the owner also treats patients. Doctor role, branch in the profile, Monday hours.
  await fillIn(page, 'doctors');
  await page.getByRole('main').getByRole('link', { name: owner.name }).click();
  await page.getByRole('checkbox', { name: 'Doctor' }).check();
  await page.getByRole('button', { name: 'Save roles' }).click();
  await expect(page.getByRole('heading', { name: 'Doctor profile' })).toBeVisible();
  const profile = page.locator('form').filter({ has: page.getByLabel('Work phone') });
  await profile.getByRole('checkbox', { name: clinic }).check();
  await profile.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(profile.getByText('Saved')).toBeVisible();
  await page.getByTestId('shift-day-1').getByRole('button', { name: '+ period' }).click();
  await page.getByRole('button', { name: 'Save schedule' }).click();
  const schedule = page.locator('form').filter({ has: page.getByRole('button', { name: 'Save schedule' }) });
  await expect(schedule.getByRole('status')).toHaveText('Saved');
  await backHome(page);
  await expect(step(page, 'doctors')).toHaveAttribute('data-done', 'true');
  await expect(step(page, 'doctorSchedules')).toHaveAttribute('data-done', 'true');

  // 7. First service with a price; the checklist is complete and the app opens the work sections.
  await fillIn(page, 'servicePrices');
  await page.getByRole('link', { name: 'Add service' }).click();
  await page.getByLabel('Name').fill('Consultation visit');
  await page.getByLabel('Category').selectOption({ label: 'Consultations' });
  await page.getByLabel('Duration, min').fill('30');
  await page.getByLabel('Price for the whole clinic, AMD').fill('5000');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('heading', { name: 'Consultation visit' })).toBeVisible();
  await page.getByTestId('tenant-name').click();
  await expect(page).toHaveURL(/\/t\/[^/]+\/calendar$/);
  await expect(page.getByRole('heading', { name: 'First clinic setup' })).toHaveCount(0);
});
