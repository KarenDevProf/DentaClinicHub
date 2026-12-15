import { useTranslation } from 'react-i18next';

export function Brand() {
  const { t } = useTranslation();
  return (
    <span className="flex items-center gap-2 font-semibold text-teal-800">
      <img src="/favicon.svg" alt="" className="size-7" />
      {t('app.name')}
    </span>
  );
}
