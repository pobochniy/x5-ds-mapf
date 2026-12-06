import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import HeartPulse from 'lucide/dist/esm/icons/heart-pulse.mjs';
import TrendingUp from 'lucide/dist/esm/icons/trending-up.mjs';
import { IconComponent } from '../shared/icons/icon.component';
import { injectI18n } from '../shared/i18n/inject-i18n';
import { HOME_SCOPES } from './home.scopes';

/**
 * Главная — промо-лендинг для жюри хакатона. Отвечает «что это, зачем и сколько даёт»
 * за пять секунд и ведёт кнопкой в симулятор (гипотеза H1, product/hypotheses.md).
 * Посыл — двойная польза одной перестановки: сборщику меньше километров, магазину больше
 * заказов (блок «Одна перестановка — две выгоды»); цифры — живой прогон express 4/40, seed 42.
 *
 * Шаблонные «Регистрация / Войти», приветствие, пространство и приглашения с главной убраны:
 * симулятор публичный и stateless, аккаунт жюри не нужен, а форма регистрации на первом
 * экране считывалась как «сырой шаблон». Код разделов /auth, /workspace, /profile, /assistant
 * в репозитории остаётся (удаление — после защиты, на отдельной ветке, см. product/PO-analysis.md);
 * вошедшему доступ к профилю и пространствам даёт шапка (top-nav), а не главная.
 */
@Component({
  selector: 'app-home',
  templateUrl: './home.component.html',
  styleUrl: './home.component.css',
  imports: [RouterLink, IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class HomeComponent {
  protected readonly i18n = injectI18n(...HOME_SCOPES);
  protected readonly icons = { HeartPulse, TrendingUp };
}