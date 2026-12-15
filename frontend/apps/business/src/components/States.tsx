import { useTranslation } from 'react-i18next';

export function Loading() {
  const { t } = useTranslation();
  return (
    <p role="status" className="p-6 text-slate-500">
      {t('common.loading')}
    </p>
  );
}

export function ErrorState({ onRetry }: { onRetry?: () => void }) {
  const { t } = useTranslation();
  return (
    <div role="alert" className="m-6 rounded-lg border border-red-200 bg-red-50 p-4 text-red-800">
      <p>{t('common.error')}</p>
      {onRetry && (
        <button type="button" onClick={onRetry} className="mt-3 rounded-md bg-white px-3 py-1.5 text-sm font-medium shadow-sm ring-1 ring-red-200 hover:bg-red-100">
          {t('common.retry')}
        </button>
      )}
    </div>
  );
}

export function Notice({ children }: { children: React.ReactNode }) {
  return <p className="m-6 rounded-lg border border-slate-200 bg-white p-6 text-slate-600">{children}</p>;
}
