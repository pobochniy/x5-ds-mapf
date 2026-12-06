import { LazyScope } from '../shared/i18n/generated/i18n-keys';

/**
 * Главная — промо-лендинг: нужен только свой словарь `home`. Строка ассистента с главной
 * убрана (промо не должно отвлекать на чат), поэтому `assistant` из скоупов убран —
 * отдельный экран /assistant грузит его сам.
 *
 * Один список на маршрут и его экраны: его грузит `withScope` в `app.routes.ts`,
 * и его же принимает `injectI18n(...)` экранов — ключ чужого словаря не скомпилируется.
 * `npm run i18n:codes` читает эти константы, чтобы знать, какие словари грузятся
 */
export const HOME_SCOPES = ['home'] as const satisfies readonly LazyScope[];
