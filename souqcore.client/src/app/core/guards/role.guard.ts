import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { I18nService } from '../i18n/i18n.service';
import { UserRole } from '../models/api.models';
import { AuthService } from '../services/auth.service';
import { ToastService } from '../services/toast.service';

export function roleGuard(allowedRoles: UserRole[]): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const i18n = inject(I18nService);
    const toast = inject(ToastService);

    const user = auth.user();
    if (!user || !auth.accessToken()) {
      toast.show(i18n.t().navSignIn, 'warning', i18n.pick('Authentication is required for this portal.', 'يرجى تسجيل الدخول للوصول لهذه البوابة.'));
      return router.createUrlTree(['/auth']);
    }

    if (!allowedRoles.includes(user.role)) {
      const roleName = i18n.roleLabel(user.role);
      toast.show(
        i18n.pick('Access restricted', 'صلاحية مقيدة'),
        'error',
        i18n.pick(`Role '${roleName}' cannot open this portal.`, `حساب '${roleName}' لا يملك صلاحية فتح هذه البوابة.`)
      );
      return router.createUrlTree([auth.routeByRole(user.role)]);
    }

    return true;
  };
}
