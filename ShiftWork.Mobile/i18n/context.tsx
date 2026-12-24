import React, { createContext, useContext, useState, useEffect, useRef } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { setDateLocale } from '@/utils/date.utils';
import en from './translations/en';
import es from './translations/es';

type TranslationDict = Record<string, unknown>;

const translationMap: Record<string, TranslationDict> = { en, es };
const LOCALE_STORAGE_KEY = '@app_locale';
// What the company last asked for, kept apart from a person's own choice, so it never wins over it.
const COMPANY_LOCALE_KEY = '@company_locale';
const SUPPORTED_LOCALES = ['en', 'es'] as const;
export type SupportedLocale = (typeof SUPPORTED_LOCALES)[number];

interface LocaleContextValue {
  t: (key: string, vars?: Record<string, string | number>) => string;
  locale: SupportedLocale;
  setLocale: (locale: SupportedLocale) => Promise<void>;
  /**
   * Applies a server-resolved language (Person.PreferredLanguage or
   * CompanySettings.DefaultLanguage). Ignored when the user has made an
   * explicit in-app choice. Remembered only to open in it without signal.
   */
  applyServerLocale: (language: string | null | undefined) => void;
}

/** Normalizes a language tag ("es-MX" → "es"); unknown tags → null. */
export function normalizeLocale(language: string | null | undefined): SupportedLocale | null {
  if (!language) return null;
  const tag = language.split('-')[0].trim().toLowerCase();
  return (SUPPORTED_LOCALES as readonly string[]).includes(tag) ? (tag as SupportedLocale) : null;
}

function getNestedValue(obj: Record<string, unknown>, dotPath: string): string | undefined {
  return dotPath.split('.').reduce<unknown>((acc, key) => {
    if (acc != null && typeof acc === 'object') return (acc as Record<string, unknown>)[key];
    return undefined;
  }, obj) as string | undefined;
}

function interpolate(text: string, vars?: Record<string, string | number>): string {
  if (!vars) return text;
  return Object.entries(vars).reduce(
    (str, [k, v]) => str.replace(new RegExp(`\\{\\{${k}\\}\\}`, 'g'), String(v)),
    text
  );
}

function detectDeviceLocale(): SupportedLocale {
  try {
    const tag = Intl.DateTimeFormat().resolvedOptions().locale.split('-')[0];
    return (SUPPORTED_LOCALES as readonly string[]).includes(tag)
      ? (tag as SupportedLocale)
      : 'en';
  } catch {
    return 'en';
  }
}

const companyLocale = async () => normalizeLocale(await AsyncStorage.getItem(COMPANY_LOCALE_KEY).catch(() => null));

const LocaleContext = createContext<LocaleContextValue>({
  t: (key) => key,
  locale: 'en',
  setLocale: async () => {},
  applyServerLocale: () => {},
});

export function LocaleProvider({ children }: { children: React.ReactNode }) {
  const [locale, setLocaleState] = useState<SupportedLocale>('en');
  // True once the user has picked a language in-app (stored choice wins over server values)
  const hasExplicitChoice = useRef(false);
  const answered = useRef(false);

  useEffect(() => {
    (async () => {
      const stored = await AsyncStorage.getItem(LOCALE_STORAGE_KEY).catch(() => null);
      const storedLocale = normalizeLocale(stored);
      if (hasExplicitChoice.current) return;
      if (storedLocale) {
        hasExplicitChoice.current = true;
        setLocaleState(storedLocale);
        return;
      }
      const given = await companyLocale();
      // The server or the person may have answered while this was being read.
      if (!answered.current && !hasExplicitChoice.current) setLocaleState(given ?? detectDeviceLocale());
    })();
  }, []);

  // While drawing, not after: the screens below write their dates in this same pass.
  setDateLocale(locale);

  function t(key: string, vars?: Record<string, string | number>): string {
    const dict = translationMap[locale] ?? en;
    const value =
      getNestedValue(dict, key) ??
      getNestedValue(en as Record<string, unknown>, key) ??
      key;
    return interpolate(value, vars);
  }

  async function setLocale(newLocale: SupportedLocale): Promise<void> {
    hasExplicitChoice.current = true;
    setLocaleState(newLocale);
    await AsyncStorage.setItem(LOCALE_STORAGE_KEY, newLocale).catch(() => {});
  }

  function applyServerLocale(language: string | null | undefined): void {
    if (hasExplicitChoice.current) return;
    const normalized = normalizeLocale(language);
    if (!normalized) return;
    answered.current = true;
    setLocaleState(normalized);
    AsyncStorage.setItem(COMPANY_LOCALE_KEY, normalized).catch(() => {});
  }

  return (
    <LocaleContext.Provider value={{ t, locale, setLocale, applyServerLocale }}>
      {children}
    </LocaleContext.Provider>
  );
}

export const useTranslation = () => useContext(LocaleContext);

/** For what speaks with no screen open, such as a notification. */
export async function translate(key: string, vars?: Record<string, string | number>): Promise<string> {
  const stored = await AsyncStorage.getItem(LOCALE_STORAGE_KEY).catch(() => null);
  const dict = translationMap[normalizeLocale(stored) ?? await companyLocale() ?? detectDeviceLocale()] ?? en;
  return interpolate(getNestedValue(dict, key) ?? getNestedValue(en as Record<string, unknown>, key) ?? key, vars);
}
