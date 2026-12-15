import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';

export function NotFoundPage() {
  const { t } = useTranslation();
  return (
    <main className="p-6">
      <h1 className="text-xl font-semibold">{t('notFound.title')}</h1>
      <Link to="/" className="mt-4 inline-block font-medium text-teal-700 underline">
        {t('notFound.home')}
      </Link>
    </main>
  );
}
