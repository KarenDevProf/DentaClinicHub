import { useTranslation } from 'react-i18next';
import { useSession } from '../session/context';

/** Logout is a form POST (not fetch): the BFF redirects the browser to Keycloak to end the SSO session too. */
export function SignOutButton() {
  const { t } = useTranslation();
  const { csrfToken } = useSession();
  return (
    <form method="post" action="/bff/logout">
      <input type="hidden" name="__RequestVerificationToken" value={csrfToken} />
      <button type="submit" className="rounded-md px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-100">
        {t('auth.signOut')}
      </button>
    </form>
  );
}
