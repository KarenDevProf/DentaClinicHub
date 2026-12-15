import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';
import hy from './locales/hy.json';
import ru from './locales/ru.json';

/** Interface languages (spec section 07). Armenian is the default for clinics in Armenia. */
export const languages = [
  { code: 'hy', label: 'Հայերեն' },
  { code: 'ru', label: 'Русский' },
  { code: 'en', label: 'English' },
] as const;

export type LanguageCode = (typeof languages)[number]['code'];

export const defaultLanguage: LanguageCode = 'hy';
const storageKey = 'dch.language';

export const resources = { hy: { translation: hy }, ru: { translation: ru }, en: { translation: en } } as const;

function isLanguage(value: string | null): value is LanguageCode {
  return languages.some((l) => l.code === value);
}

/** Only the UI language is stored in the browser; no clinic or patient data is kept in localStorage. */
export function initialLanguage(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): LanguageCode {
  const saved = storage?.getItem(storageKey) ?? null;
  return isLanguage(saved) ? saved : defaultLanguage;
}

export function changeLanguage(code: LanguageCode) {
  globalThis.localStorage?.setItem(storageKey, code);
  document.documentElement.lang = code;
  return i18n.changeLanguage(code);
}

export function initI18n(language: LanguageCode = initialLanguage()) {
  if (typeof document !== 'undefined') {
    document.documentElement.lang = language;
  }
  return i18n.use(initReactI18next).init({
    resources,
    lng: language,
    fallbackLng: 'en',
    interpolation: { escapeValue: false },
    returnNull: false,
  });
}

export default i18n;
