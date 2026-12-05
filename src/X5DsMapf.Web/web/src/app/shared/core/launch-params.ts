import { safeStorage } from './safe-storage';

/**
 * Параметры запуска mini-app, которые снял инлайн-скрипт `index.html` до старта Angular
 * (спец. accounts, 5.6):
 *
 * - `tg` — подписанный `initData` Telegram из фрагмента `#tgWebAppData=…`.
 *
 * Сначала память страницы — этот запуск, потом `sessionStorage` — после перезагрузки
 * вкладки, когда адрес уже другой
 */
export type LaunchParam = 'tg';

/** Префикс ключей в `sessionStorage`; тот же, что пишет скрипт в `index.html` */
export const LAUNCH_STORAGE_PREFIX = 'x5dsmapfLaunch.';

export function launchParam(name: LaunchParam): string | undefined {
  const fromPage = (window as { __x5dsmapfLaunch?: Partial<Record<LaunchParam, string>> }).__x5dsmapfLaunch?.[name];
  if (fromPage) return fromPage;

  // Стороннему фрейму хранилище могут не дать — `safeStorage` это переживает
  return safeStorage.get(LAUNCH_STORAGE_PREFIX + name, 'session') || undefined;
}
