import { Routes } from '@angular/router';
import { roleGuard } from './core/guards/role.guard';
import { StorefrontPage } from './features/storefront/storefront.page';

export const APP_ROUTES: Routes = [
  { path: '', title: 'SouqCore Studio — Curated Marketplace', component: StorefrontPage },
  {
    path: 'product/:id',
    title: 'Product Details — SouqCore',
    loadComponent: () => import('./features/product-detail/product-detail.page').then((m) => m.ProductDetailPage)
  },
  {
    path: 'auth',
    title: 'Sign In — SouqCore',
    loadComponent: () => import('./features/auth/auth.page').then((m) => m.AuthPage)
  },
  {
    path: 'cart',
    title: 'Shopping Bag & Checkout — SouqCore',
    canActivate: [roleGuard(['Customer'])],
    loadComponent: () => import('./features/cart/cart-checkout.page').then((m) => m.CartCheckoutPage)
  },
  {
    path: 'checkout/paymob-callback',
    title: 'Payment Verification — SouqCore',
    loadComponent: () => import('./features/checkout/paymob-callback.page').then((m) => m.PaymobCallbackPage)
  },
  {
    path: 'orders',
    title: 'My Orders — SouqCore',
    canActivate: [roleGuard(['Customer'])],
    loadComponent: () => import('./features/orders/my-orders.page').then((m) => m.MyOrdersPage)
  },
  {
    path: 'account',
    title: 'Account & Settings — SouqCore',
    canActivate: [roleGuard(['Customer', 'Vendor', 'Admin'])],
    loadComponent: () => import('./features/account/account.page').then((m) => m.AccountPage)
  },
  {
    path: 'vendor',
    title: 'Vendor Studio — SouqCore',
    canActivate: [roleGuard(['Vendor'])],
    loadComponent: () => import('./features/vendor/vendor-studio.page').then((m) => m.VendorStudioPage)
  },
  {
    path: 'admin',
    title: 'Admin Console — SouqCore',
    canActivate: [roleGuard(['Admin'])],
    loadComponent: () => import('./features/admin/admin-console.page').then((m) => m.AdminConsolePage)
  },
  {
    path: 'control-plane',
    title: 'System Control Plane — SouqCore',
    canActivate: [roleGuard(['Admin'])],
    loadComponent: () => import('./features/control-plane/system-control.page').then((m) => m.SystemControlPage)
  },
  { path: '**', redirectTo: '' }
];
