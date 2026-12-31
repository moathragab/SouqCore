import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const isAuthEndpoint = req.url.includes('/api/v1/auth/');
  const isRefreshOrLogout =
    req.url.includes('/api/v1/auth/refresh') ||
    req.url.includes('/api/v1/auth/logout') ||
    req.url.includes('/api/v1/auth/login') ||
    req.url.includes('/api/v1/auth/register') ||
    req.url.includes('/api/v1/auth/demo-login') ||
    req.url.includes('/api/v1/auth/google');

  const token = auth.accessToken();
  const cloned =
    token && req.url.startsWith('/api/')
      ? req.clone({
          setHeaders: { Authorization: `Bearer ${token}` },
          withCredentials: isAuthEndpoint ? true : req.withCredentials
        })
      : req.clone({
          withCredentials: isAuthEndpoint ? true : req.withCredentials
        });

  return next(cloned).pipe(
    catchError((err: unknown) => {
      if (
        err instanceof HttpErrorResponse &&
        err.status === 401 &&
        req.url.startsWith('/api/') &&
        !isRefreshOrLogout &&
        auth.user() !== null
      ) {
        return auth.refreshSession().pipe(
          switchMap((session) => {
            if (!session) {
              if (!router.url.startsWith('/auth')) {
                void router.navigate(['/auth']);
              }
              return throwError(() => err);
            }
            const retried = cloned.clone({
              setHeaders: { Authorization: `Bearer ${session.tokens.accessToken}` }
            });
            return next(retried);
          })
        );
      }

      return throwError(() => err);
    })
  );
};
