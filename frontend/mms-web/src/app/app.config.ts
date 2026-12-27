import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  LOCALE_ID,
  inject,
  isDevMode,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideAnimationsAsync } from '@angular/platform-browser/animations/async';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { registerLocaleData } from '@angular/common';
import localeVi from '@angular/common/locales/vi';
import { affectedRowsInterceptor } from './core/interceptors/affected-rows.interceptor';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { AppUpdateService } from './core/services/app-update.service';
import { routes } from './app.routes';

registerLocaleData(localeVi, 'vi');

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withInterceptors([authInterceptor, affectedRowsInterceptor])),
    provideAnimationsAsync(),
    { provide: LOCALE_ID, useValue: 'vi' },

    /**
     * Service worker chỉ bật ở bản build production: để nó chạy lúc `ng serve`
     * thì mỗi lần sửa code lại phải xoá cache bằng tay.
     *
     * `registerWhenStable:30000` đăng ký sau khi app ổn định, chậm nhất 30
     * giây — không tranh băng thông với lần tải màn hình đầu tiên.
     */
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
    provideAppInitializer(() => void inject(AppUpdateService).start()),
  ],
};
