import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding, withInMemoryScrolling } from '@angular/router';

import { provideAmsApi } from './core/api/api.providers';
import { bearerTokenInterceptor } from './core/auth/bearer-token.interceptor';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),

    // Zoneless: `zone.js` is not a dependency of this project at all, so this is
    // the only change-detection strategy available and there is no way to
    // accidentally regress to zone-based rendering by importing something.
    provideZonelessChangeDetection(),

    provideRouter(
      routes,
      withComponentInputBinding(),
      // A grid scrolled halfway down should not decide where the next screen
      // starts. Restoration keeps the back button honest on the way back.
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled', anchorScrolling: 'enabled' }),
    ),

    // withFetch so requests are cancellable and work under zoneless change
    // detection; the interceptor attaches the session token to every API call.
    provideHttpClient(withFetch(), withInterceptors([bearerTokenInterceptor])),

    provideAmsApi(),
  ],
};
