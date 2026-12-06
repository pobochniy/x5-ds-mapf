import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { HomeComponent } from './home.component';
import { I18nService } from '../shared/i18n/i18n.service';
import { loadAllScopes } from '../shared/i18n/i18n.testing';

describe('HomeComponent (promo landing)', () => {
  let fixture: ComponentFixture<HomeComponent>;
  let el: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HomeComponent],
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([]),
        provideHttpClient()
      ]
    }).compileComponents();

    await loadAllScopes(TestBed.inject(I18nService));
    fixture = TestBed.createComponent(HomeComponent);
    el = fixture.nativeElement;
    await fixture.whenStable();
  });

  it('should present the darkstore value proposition to a guest', () => {
    expect(el.querySelector('.promo-title')?.textContent).toContain('Цифровой двойник даркстора');
    expect(el.querySelector('.promo-subtitle')?.textContent).toContain('Меньше километров — сборщикам, больше заказов — магазину');
  });

  // Посыл продукта — двойная польза одной перестановки: людям и ритейлу
  it('should show the double benefit: less walking for pickers and more orders for the store', () => {
    expect(el.querySelector('.promo-benefit-people')?.textContent).toContain('2,7 км меньше пешком');
    expect(el.querySelector('.promo-benefit-retail')?.textContent).toContain('Запас ёмкости +15%');
  });

  // Гипотеза H1: жюри за 5 секунд доходит до симулятора, а не упирается в форму регистрации
  it('should lead a guest straight to the simulator, not to a sign-up form', () => {
    expect(el.querySelector('#promo-run')?.getAttribute('href')).toBe('/simulation');
    expect(el.querySelector('#promo-open')?.getAttribute('href')).toBe('/simulation');
    // Кнопок входа/регистрации на главной больше нет — аккаунт жюри не нужен
    expect(el.querySelector('a[href="/auth/login"]')).toBeNull();
    expect(el.querySelector('a[href="/auth/register"]')).toBeNull();
    expect(el.textContent).not.toContain('Войти');
  });

  it('should show measurable-benefit stats, feature cards and how-it-works steps', () => {
    expect(el.querySelectorAll('.promo-stat').length).toBe(3);
    expect(el.querySelectorAll('.promo-card').length).toBe(4);
    expect(el.querySelectorAll('.promo-step').length).toBe(3);
  });
});