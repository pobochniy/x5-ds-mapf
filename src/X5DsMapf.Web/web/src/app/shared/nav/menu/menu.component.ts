import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import Boxes from 'lucide/dist/esm/icons/boxes.mjs';
import CircleQuestionMark from 'lucide/dist/esm/icons/circle-question-mark.mjs';
import House from 'lucide/dist/esm/icons/house.mjs';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { MenuStateService } from '../menu-state.service';
import { IconComponent } from '../../icons/icon.component';
import { injectI18n } from '../../i18n/inject-i18n';

/**
 * Сайдбар-меню. Порядок пунктов — по продуктовой логике хакатона: Главная (промо) →
 * Симулятор даркстора (ядро продукта) → Справка (буклет для жюри). Шаблонные «Профиль»
 * и «Участники» из меню убраны: публичный симулятор не требует аккаунта, а профиль и
 * участники остались доступны вошедшему через шапку (top-nav) — см. product/PO-analysis.md
 */
@Component({
  selector: 'shared-nav-menu',
  templateUrl: './menu.component.html',
  styleUrls: ['./menu.component.css'],
  imports: [RouterLink, RouterLinkActive, IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class NavMenuComponent {
  protected readonly icons = { Boxes, CircleQuestionMark, House };

  protected readonly i18n = injectI18n();

  private readonly menu = inject(MenuStateService);

  readonly isExpanded = this.menu.expanded;

  toggleMenu() {
    this.menu.toggle();
  }

  /**
   * В мобильном виде меню выезжает поверх страницы, и после перехода по пункту
   * оно закрывает собой то, куда человек только что перешёл, — сворачиваем.
   * На широком экране меню стоит сбоку и ничего не перекрывает
   */
  onItemClick() {
    if (window.matchMedia('(max-width: 768px)').matches) this.menu.collapse();
  }
}