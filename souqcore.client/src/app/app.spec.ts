import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { APP_ROUTES } from './app.routes';
import { I18nService } from './core/i18n/i18n.service';
import { AuthService } from './core/services/auth.service';
import { PagedResult, ProductSummary, VendorSummary } from './core/models/api.models';
import { StorefrontPage } from './features/storefront/storefront.page';

describe('SouqCore Web Application', () => {
  beforeEach(async () => {
    localStorage.clear();
    await TestBed.configureTestingModule({
      imports: [App, StorefrontPage],
      providers: [provideRouter(APP_ROUTES), provideHttpClient(), provideHttpClientTesting()]
    }).compileComponents();
  });

  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
  });

  it('creates the standalone root App shell', () => {
    const fixture = TestBed.createComponent(App);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('defaults to English (LTR) and toggles cleanly to Arabic (RTL)', () => {
    const i18n = TestBed.inject(I18nService);
    expect(i18n.lang()).toBe('en');
    expect(i18n.isRtl()).toBe(false);
    expect(i18n.t().navShop).toBe('Shop');

    i18n.toggleLanguage();
    TestBed.flushEffects();
    expect(i18n.lang()).toBe('ar');
    expect(i18n.isRtl()).toBe(true);
    expect(document.documentElement.dir).toBe('rtl');
    expect(i18n.t().navShop).toBe('المتجر');

    i18n.setLanguage('en');
    TestBed.flushEffects();
    expect(document.documentElement.dir).toBe('ltr');
  });

  it('loads curated vendors and catalog products in StorefrontPage', () => {
    const httpMock = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(StorefrontPage);
    fixture.detectChanges();

    const vendorsReq = httpMock.expectOne('/api/v1/catalog/vendors');
    const mockVendors: VendorSummary[] = [
      {
        id: 'v1',
        slug: 'nord-audio',
        nameEn: 'Nord Audio',
        nameAr: 'نورد للصوتيات',
        descriptionEn: 'Studio audio gear',
        descriptionAr: 'معدات صوتية',
        status: 'Approved'
      }
    ];
    vendorsReq.flush(mockVendors);

    const productsReq = httpMock.expectOne('/api/v1/catalog/products?sortBy=featured&page=1&pageSize=12');
    const mockProducts: PagedResult<ProductSummary> = {
      items: [
        {
          id: 'p1',
          vendorStoreId: 'v1',
          vendorNameEn: 'Nord Audio',
          vendorNameAr: 'نورد للصوتيات',
          sku: 'AURA-01',
          nameEn: 'AURA-01 Reference Headphones',
          nameAr: 'سماعات أورا-01 المرجعية',
          category: 'Audio',
          price: 240,
          currency: 'USD',
          imageUrl: '/images/products/aura-headphones.jpg',
          availableQuantity: 12,
          reservedQuantity: 0,
          isLowStock: false
        }
      ],
      totalCount: 1,
      page: 1,
      pageSize: 12
    };
    productsReq.flush(mockProducts);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.textContent).toContain('AURA-01 Reference Headphones');
    expect(compiled.textContent).toContain('$240.00');
  });

  it('maps role routes cleanly for Customer, Vendor, and Admin', () => {
    const auth = TestBed.inject(AuthService);
    expect(auth.routeByRole('Customer')).toBe('/');
    expect(auth.routeByRole('Vendor')).toBe('/vendor');
    expect(auth.routeByRole('Admin')).toBe('/admin');
  });

  it('renders clean storefront navbar with SVG emblem and without developer telemetry', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.sc-brand-mark svg')).toBeTruthy();
    expect(el.textContent).not.toContain('SignalR');
    expect(el.textContent).not.toContain('Demo Portal');
  });

  it('switches storefront into Preview Mode without buyer Add to Bag buttons for Vendor and Admin', () => {
    const httpMock = TestBed.inject(HttpTestingController);
    const auth = TestBed.inject(AuthService);

    auth.demoLogin('Vendor').subscribe();
    httpMock.expectOne('/api/v1/auth/demo-login').flush({
      user: {
        id: 'u1',
        email: 'vendor@souqcore.dev',
        fullName: 'Karim Nabil',
        role: 'Vendor',
        vendorStoreId: 'v1',
        vendorStatus: 'Approved',
        vendorNameEn: 'Nord Audio',
        vendorNameAr: 'نورد للصوتيات'
      },
      tokens: { accessToken: 'tok', refreshToken: 'ref', expiresAtUtc: '2027-01-01T00:00:00Z' }
    });

    const fixture = TestBed.createComponent(StorefrontPage);
    fixture.detectChanges();

    httpMock.expectOne('/api/v1/catalog/vendors').flush([]);
    httpMock.expectOne('/api/v1/catalog/products?sortBy=featured&page=1&pageSize=12').flush({
      items: [
        {
          id: 'p1',
          vendorStoreId: 'v1',
          vendorNameEn: 'Nord Audio',
          vendorNameAr: 'نورد للصوتيات',
          sku: 'AURA-01',
          nameEn: 'AURA-01 Reference Headphones',
          nameAr: 'سماعات أورا-01 المرجعية',
          category: 'Audio',
          price: 240,
          currency: 'USD',
          imageUrl: '/images/products/aura-headphones.jpg',
          availableQuantity: 12,
          reservedQuantity: 0,
          isLowStock: false
        }
      ],
      totalCount: 1,
      page: 1,
      pageSize: 12
    });
    httpMock.match('/api/v1/notifications').forEach((r) => r.flush({ unreadCount: 0, items: [] }));
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.textContent).toContain('Storefront Preview Mode');
    expect(compiled.textContent).toContain('Edit in Studio');
    expect(compiled.textContent).not.toContain('Add to Bag');
  });

  it('localizes roles cleanly in EN/AR and syncs user fullName across AuthService', () => {
    const i18n = TestBed.inject(I18nService);
    const auth = TestBed.inject(AuthService);

    expect(i18n.roleLabel('Vendor')).toBe('Vendor');
    i18n.setLanguage('ar');
    expect(i18n.roleLabel('Customer')).toBe('عميل');
    expect(i18n.roleLabel('Vendor')).toBe('تاجر');
    expect(i18n.roleLabel('Admin')).toBe('إدارة');
    i18n.setLanguage('en');

    auth.user.set({
      id: 'u-1',
      email: 'customer@souqcore.dev',
      fullName: 'Old Name',
      role: 'Customer',
      vendorStoreId: null,
      vendorStatus: null,
      vendorNameEn: null,
      vendorNameAr: null
    });
    auth.patchUserName('Omar Khaled');
    expect(auth.user()?.fullName).toBe('Omar Khaled');
  });
});
