import { useTranslation } from 'react-i18next';
import { Brand } from '../components/Brand';
import { LanguageSwitcher } from '../components/LanguageSwitcher';
import { currentLocation, loginUrl } from '../session/session';

export function SignInPage() {
  const { t } = useTranslation();
  return (
    <main className="flex min-h-screen items-center justify-center p-6">
      <div className="w-full max-w-md rounded-2xl bg-white p-8 shadow-sm ring-1 ring-slate-200">
        <div className="flex items-center justify-between">
          <Brand />
          <LanguageSwitcher />
        </div>
        <h1 className="mt-8 text-xl font-semibold">{t('auth.title')}</h1>
        <p className="mt-2 text-sm text-slate-600">{t('auth.description')}</p>
        <a
          href={loginUrl(currentLocation())}
          className="mt-6 block rounded-lg bg-teal-700 px-4 py-2.5 text-center font-medium text-white hover:bg-teal-800"
        >
          {t('auth.signIn')}
        </a>
      </div>
    </main>
  );
}
