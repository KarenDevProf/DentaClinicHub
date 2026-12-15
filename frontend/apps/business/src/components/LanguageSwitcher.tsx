import { useTranslation } from 'react-i18next';
import { changeLanguage, languages, type LanguageCode } from '../i18n';

export function LanguageSwitcher() {
  const { t, i18n } = useTranslation();
  return (
    <label className="flex items-center gap-2 text-sm text-slate-600">
      <span className="sr-only">{t('common.language')}</span>
      <select
        aria-label={t('common.language')}
        value={i18n.language}
        onChange={(e) => void changeLanguage(e.target.value as LanguageCode)}
        className="rounded-md border border-slate-300 bg-white px-2 py-1 text-sm"
      >
        {languages.map((l) => (
          <option key={l.code} value={l.code}>
            {l.label}
          </option>
        ))}
      </select>
    </label>
  );
}
