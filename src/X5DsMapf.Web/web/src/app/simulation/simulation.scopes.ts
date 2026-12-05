import { LazyScope } from '../shared/i18n/generated/i18n-keys';

/**
 * Симулятор даркстора (спец. simulation): публичный демо-раздел хакатона.
 *
 * Один список на маршрут и его экраны: его грузит `withScope` в `app.routes.ts`,
 * и его же принимает `injectI18n(...)` экранов — ключ чужого словаря не скомпилируется
 */
export const SIMULATION_SCOPES = ['simulation'] as const satisfies readonly LazyScope[];