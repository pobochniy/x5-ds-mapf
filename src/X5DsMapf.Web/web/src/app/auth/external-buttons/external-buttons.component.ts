import { ChangeDetectionStrategy, Component, OnInit, input, signal } from '@angular/core';
import { ExternalLoginService } from '../../shared/core/external-login.service';
import { ExternalProvider, ExternalPurpose } from '../../shared/models/external-login.model';
import { injectI18n } from '../../shared/i18n/inject-i18n';
import { AUTH_SCOPES } from '../auth.scopes';

/**
 * «Войти через Telegram» под формой входа, регистрации, восстановления
 * и лендинга приглашения (спец. accounts, 5.1). Один сценарий для всех страниц: неизвестный
 * вход заводит аккаунт, известный — входит. Площадка, выключенная на сервере, кнопки не
 * получает; не включена — блока нет вовсе. Исключение — восстановление доступа
 * (`purpose="recover"`, 8.3): там только вход в существующий аккаунт
 */
@Component({
  selector: 'auth-external-buttons',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (enabled().telegram) {
      <div class="d-grid gap-2 mt-3" id="external-logins">
        <div class="text-center form-text">{{ i18n.t('auth.external.or') }}</div>
        <button type="button" class="btn btn-outline-primary" id="login-telegram"
                [disabled]="busy()" (click)="go('telegram')">
          {{ i18n.t('auth.external.telegram') }}
        </button>
        @if (failed()) {
          <div class="text-danger small text-center" id="external-start-failed">{{ i18n.t('auth.error.externalFailed') }}</div>
        }
      </div>
    }
  `
})
export class ExternalButtonsComponent implements OnInit {
  protected readonly i18n = injectI18n(...AUTH_SCOPES);

  /** Куда вернуться после входа: главная или приглашение, с которого начали */
  readonly returnUrl = input('/');

  /** Вход с заведением аккаунта (`login`) или только в существующий (`recover`) */
  readonly purpose = input<Extract<ExternalPurpose, 'login' | 'recover'>>('login');

  protected readonly enabled = signal<Record<ExternalProvider, boolean>>({ telegram: false });
  protected readonly busy = signal(false);
  protected readonly failed = signal(false);

  constructor(private external: ExternalLoginService) {}

  async ngOnInit(): Promise<void> {
    this.enabled.set(await this.external.enabled());
  }

  protected async go(provider: ExternalProvider): Promise<void> {
    this.busy.set(true);
    this.failed.set(false);
    try {
      await this.external.start(provider, this.purpose(), this.returnUrl());
    } catch {
      // Окно Telegram заблокировано или сервер не отдал параметры площадки
      this.failed.set(true);
    } finally {
      // Telegram уводит или окно закрыли: кнопка снова живая
      this.busy.set(false);
    }
  }
}
