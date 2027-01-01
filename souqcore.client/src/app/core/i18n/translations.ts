export type AppLang = 'en' | 'ar';

export interface TranslationDictionary {
  brandTagline: string;
  navShop: string;
  navPreviewShop: string;
  navOrders: string;
  navCart: string;
  navAccount: string;
  navVendorStudio: string;
  navAdminConsole: string;
  navSystemControl: string;
  navSignIn: string;
  navSignOut: string;
  notificationsTitle: string;
  markAllRead: string;
  notificationsEmpty: string;
  heroEyebrow: string;
  heroTitle: string;
  heroSubtitle: string;
  heroExploreBtn: string;
  heroVendorBtn: string;
  statVendors: string;
  statProducts: string;
  statPaymentSplit: string;
  studiosHeading: string;
  studiosSubheading: string;
  allVendors: string;
  allCategories: string;
  searchPlaceholder: string;
  minPrice: string;
  maxPrice: string;
  inStockOnly: string;
  sortBy: string;
  sortFeatured: string;
  sortPriceAsc: string;
  sortPriceDesc: string;
  sortNewest: string;
  resetFilters: string;
  showingResults: string;
  noProductsTitle: string;
  noProductsDesc: string;
  inStock: string;
  lowStock: string;
  outOfStock: string;
  leftUnit: string;
  reservedHold: string;
  addToCart: string;
  adding: string;
  viewDetails: string;
  backToCatalog: string;
  quantity: string;
  soldBy: string;
  availableUnits: string;
  lowStockThreshold: string;
  wishlistAdd: string;
  wishlistSaved: string;
  reviewsHeading: string;
  writeReviewTitle: string;
  reviewSubmitBtn: string;
  verifiedPurchase: string;
  authTitle: string;
  authSubtitle: string;
  tabLogin: string;
  tabRegisterCustomer: string;
  tabRegisterVendor: string;
  emailLabel: string;
  passwordLabel: string;
  fullNameLabel: string;
  storeSlugLabel: string;
  storeNameEnLabel: string;
  storeNameArLabel: string;
  storeDescEnLabel: string;
  storeDescArLabel: string;
  signInBtn: string;
  createAccountBtn: string;
  createVendorBtn: string;
  orContinueWith: string;
  googleNotReady: string;
  demoTitle: string;
  demoSubtitle: string;
  demoPasswordHint: string;
  cartTitle: string;
  cartSubtitle: string;
  cartEmptyTitle: string;
  cartEmptyDesc: string;
  browseProducts: string;
  clearCart: string;
  vendorSubtotal: string;
  orderSummary: string;
  savedAddressSelect: string;
  shippingCity: string;
  shippingAddress: string;
  promoCodeLabel: string;
  applyPromoBtn: string;
  removePromoBtn: string;
  promoDiscountLabel: string;
  paymentMethod: string;
  paymobLabel: string;
  paymobDesc: string;
  paymobCardHint: string;
  simulationLabel: string;
  simulationDesc: string;
  checkoutSubmit: string;
  processingCheckout: string;
  cardPayTitle: string;
  cardPaySubtitle: string;
  cardHolderLabel: string;
  cardNumberLabel: string;
  cardExpiryLabel: string;
  cardCvvLabel: string;
  cardTestCardsHint: string;
  cardFillApprove: string;
  cardFillDecline: string;
  cardPayNowBtn: string;
  cardProcessingBtn: string;
  cardCancelBackBtn: string;
  cardValidationError: string;
  paymentCancelledNotice: string;
  paymentDeclinedNotice: string;
  orderConfirmedTitle: string;
  orderConfirmedSubtitle: string;
  paymobRedirecting: string;
  paymobConfirmTitle: string;
  paymobConfirmChecking: string;
  paymobConfirmSuccess: string;
  paymobConfirmFailed: string;
  returnToBag: string;
  goToMyOrders: string;
  ordersTitle: string;
  ordersSubtitle: string;
  ordersEmptyTitle: string;
  ordersEmptyDesc: string;
  orderNumber: string;
  placedOn: string;
  reservationExpires: string;
  shippingTo: string;
  cancelOrder: string;
  completePendingPay: string;
  refundSubOrder: string;
  trackingCode: string;
  accountTitle: string;
  accountSubtitle: string;
  tabProfile: string;
  tabAddresses: string;
  tabWishlist: string;
  tabSecurity: string;
  phoneLabel: string;
  preferredLangLabel: string;
  notifyOrdersLabel: string;
  notifyPromosLabel: string;
  saveSettingsBtn: string;
  currentPasswordLabel: string;
  newPasswordLabel: string;
  updatePasswordBtn: string;
  addAddressTitle: string;
  addressLabelField: string;
  recipientField: string;
  postalCodeField: string;
  defaultAddressBadge: string;
  setDefaultLabel: string;
  saveAddressBtn: string;
  deleteBtn: string;
  vendorStudioTitle: string;
  vendorStudioSubtitle: string;
  vendorPendingBanner: string;
  vendorSuspendedBanner: string;
  tabVendorOverview: string;
  tabVendorCatalog: string;
  tabVendorOrders: string;
  tabVendorFinance: string;
  tabVendorSettings: string;
  kpiNetBalance: string;
  kpiGrossSales: string;
  kpiPlatformFees: string;
  kpiRefunds: string;
  lowStockAlertsTitle: string;
  addNewProduct: string;
  editProduct: string;
  skuCode: string;
  productNameEn: string;
  productNameAr: string;
  categoryLabel: string;
  priceUsd: string;
  initialStock: string;
  uploadImageBtn: string;
  uploadingImage: string;
  imageUrlLabel: string;
  productActive: string;
  saveProduct: string;
  cancelEdit: string;
  productsInventory: string;
  newStockQty: string;
  updateStockBtn: string;
  vendorOrdersQueue: string;
  startProcessing: string;
  markShipped: string;
  markDelivered: string;
  enterTrackingPlaceholder: string;
  financialLedger: string;
  vendorSettingsTitle: string;
  supportEmailLabel: string;
  supportPhoneLabel: string;
  originCityLabel: string;
  returnPolicyLabel: string;
  shippingSlaLabel: string;
  acceptingOrdersLabel: string;
  adminConsoleTitle: string;
  adminConsoleSubtitle: string;
  tabAdminOverview: string;
  tabAdminUsers: string;
  tabAdminStudios: string;
  tabAdminCatalog: string;
  tabAdminOrders: string;
  tabAdminCoupons: string;
  tabAdminSettings: string;
  kpiGmv: string;
  kpiNetVolume: string;
  kpiPlatformRevenue: string;
  kpiPendingVendors: string;
  infraHealthTitle: string;
  platformOperational: string;
  vendorGovernanceTitle: string;
  commissionRate: string;
  approveStore: string;
  suspendStore: string;
  webhooksAuditTitle: string;
  outboxQueueTitle: string;
  releaseExpiredBtn: string;
  footerSummary: string;
  footerArchitecture: string;
  customerRequiredNotice: string;
  previewBannerVendor: string;
  previewBannerAdmin: string;
  backToVendorStudio: string;
  backToAdminConsole: string;
  editInVendorStudio: string;
  previewRoleNote: string;
  prevPage: string;
  nextPage: string;
  pageOf: string;
}

export const TRANSLATIONS: Record<AppLang, TranslationDictionary> = {
  en: {
    brandTagline: 'Design & Craft Marketplace',
    navShop: 'Shop',
    navPreviewShop: 'View Storefront',
    navOrders: 'My Orders',
    navCart: 'Bag',
    navAccount: 'Account',
    navVendorStudio: 'Vendor Studio',
    navAdminConsole: 'Admin Console',
    navSystemControl: 'System Control',
    navSignIn: 'Sign In',
    navSignOut: 'Sign Out',
    notificationsTitle: 'Notifications',
    markAllRead: 'Mark all read',
    notificationsEmpty: 'You are all caught up — no notifications yet.',
    heroEyebrow: 'Curated Independent Studios',
    heroTitle: 'Objects built to endure, direct from independent studios.',
    heroSubtitle:
      'Discover studio-grade audio, workspace essentials, precision optics, architectural lighting, and specialty coffee from verified makers — unified in one seamless bag with buyer protection.',
    heroExploreBtn: 'Explore Collection',
    heroVendorBtn: 'Sign In / Join',
    statVendors: 'Verified Studios',
    statProducts: 'Curated Objects',
    statPaymentSplit: 'Buyer Protection',
    studiosHeading: 'Featured Independent Studios',
    studiosSubheading: 'Shop directly from verified makers and workshops',
    allVendors: 'All Studios',
    allCategories: 'All',
    searchPlaceholder: 'Search products, SKU, or studio...',
    minPrice: 'Min $',
    maxPrice: 'Max $',
    inStockOnly: 'In Stock Only',
    sortBy: 'Sort',
    sortFeatured: 'Featured',
    sortPriceAsc: 'Price: Low to High',
    sortPriceDesc: 'Price: High to Low',
    sortNewest: 'Newest',
    resetFilters: 'Reset',
    showingResults: 'Showing {count} of {total} items',
    noProductsTitle: 'No matching items found',
    noProductsDesc: 'Try adjusting your search query, category filter, or price range.',
    inStock: 'In Stock',
    lowStock: 'Low Stock',
    outOfStock: 'Out of Stock',
    leftUnit: 'left',
    reservedHold: 'reserved',
    addToCart: 'Add to Bag',
    adding: 'Adding...',
    viewDetails: 'Details',
    backToCatalog: 'Back to Shop',
    quantity: 'Quantity',
    soldBy: 'Sold & Fulfilled by',
    availableUnits: 'Available units',
    lowStockThreshold: 'Alert threshold',
    wishlistAdd: 'Save to Wishlist',
    wishlistSaved: 'Saved in Wishlist',
    reviewsHeading: 'Customer Reviews & Ratings',
    writeReviewTitle: 'Write a Verified Review',
    reviewSubmitBtn: 'Publish Review',
    verifiedPurchase: 'Verified Purchase',
    authTitle: 'Welcome to SouqCore',
    authSubtitle: 'Sign in with your email, continue with Google, or explore the marketplace using a sample account below.',
    tabLogin: 'Sign In',
    tabRegisterCustomer: 'Create Account',
    tabRegisterVendor: 'Open a Studio',
    emailLabel: 'Email Address',
    passwordLabel: 'Password',
    fullNameLabel: 'Full Name',
    storeSlugLabel: 'Store URL Slug (e.g. cairo-craft)',
    storeNameEnLabel: 'Store Name (English)',
    storeNameArLabel: 'Store Name (Arabic)',
    storeDescEnLabel: 'Store Description (English)',
    storeDescArLabel: 'Store Description (Arabic)',
    signInBtn: 'Sign In',
    createAccountBtn: 'Create Customer Account',
    createVendorBtn: 'Submit Studio Application',
    orContinueWith: 'Or continue with Google',
    googleNotReady: 'Google Sign-In is initializing...',
    demoTitle: 'Quick Access · Sample Accounts',
    demoSubtitle: 'Sign in with one click to preview the Customer, Vendor Studio, or Admin experience.',
    demoPasswordHint: 'Sample passwords: Customer123! · Vendor123! · Admin123!',
    cartTitle: 'Your Shopping Bag',
    cartSubtitle: 'Items are grouped by studio for direct, transparent fulfillment.',
    cartEmptyTitle: 'Your bag is empty',
    cartEmptyDesc: 'Explore curated audio, workspace tools, optics, lighting, and specialty coffee from our studios.',
    browseProducts: 'Browse Collection',
    clearCart: 'Clear Bag',
    vendorSubtotal: 'Studio Subtotal',
    orderSummary: 'Order Summary & Checkout',
    savedAddressSelect: 'Saved Shipping Address',
    shippingCity: 'Shipping City',
    shippingAddress: 'Street & Delivery Address',
    promoCodeLabel: 'Promo Code (try WELCOME10 or SOUQ25)',
    applyPromoBtn: 'Apply',
    removePromoBtn: 'Remove',
    promoDiscountLabel: 'Promo Discount',
    paymentMethod: 'Payment Method',
    paymobLabel: 'Paymob Egypt (Card · EGP)',
    paymobDesc: 'Pay securely in Egyptian Pounds via Paymob Hosted Checkout.',
    paymobCardHint: 'Test Card: 4111 1111 1111 1111 · Exp 12/29 · CVV 123',
    simulationLabel: 'Credit / Debit Card (USD)',
    simulationDesc: 'Pay directly with Visa or Mastercard in our secure sandbox checkout.',
    checkoutSubmit: 'Continue to Payment',
    processingCheckout: 'Preparing Checkout...',
    cardPayTitle: 'Card Payment Details',
    cardPaySubtitle: 'Enter your card details below. Your items are reserved for 15 minutes while you complete payment.',
    cardHolderLabel: 'Cardholder Name',
    cardNumberLabel: 'Card Number',
    cardExpiryLabel: 'Expiry (MM/YY)',
    cardCvvLabel: 'Security Code (CVV)',
    cardTestCardsHint: 'Sandbox test cards (click to autofill):',
    cardFillApprove: 'Visa Test · Approve',
    cardFillDecline: 'Test Card · Decline',
    cardPayNowBtn: 'Pay {amount}',
    cardProcessingBtn: 'Authorizing Payment...',
    cardCancelBackBtn: 'Cancel & Return to Bag',
    cardValidationError: 'Please enter a valid cardholder name, 16-digit card number, MM/YY expiry, and 3–4 digit CVV.',
    paymentCancelledNotice: 'Payment was not completed. Your items are still saved in your bag.',
    paymentDeclinedNotice: 'Your card was declined. Your items remain saved in your bag — please try another card.',
    orderConfirmedTitle: 'Order Confirmed',
    orderConfirmedSubtitle: 'Thank you for your purchase. Each studio has received your order and will prepare it for shipment.',
    paymobRedirecting: 'Opening Paymob Secure Checkout...',
    paymobConfirmTitle: 'Payment Confirmation',
    paymobConfirmChecking: 'Confirming your payment with Paymob...',
    paymobConfirmSuccess: 'Payment confirmed! Your order is now being prepared by our studios.',
    paymobConfirmFailed: 'Payment was not completed. Your items are still saved in your bag.',
    returnToBag: 'Return to Bag',
    goToMyOrders: 'View My Orders',
    ordersTitle: 'My Orders',
    ordersSubtitle: 'Track every shipment and delivery update across your studio orders in real time.',
    ordersEmptyTitle: 'No orders yet',
    ordersEmptyDesc: 'Complete your first order from the bag to track shipments and deliveries here.',
    orderNumber: 'Order',
    placedOn: 'Placed',
    reservationExpires: 'Hold expires',
    shippingTo: 'Ship to',
    cancelOrder: 'Cancel Unpaid Order',
    completePendingPay: 'Complete Payment',
    refundSubOrder: 'Request Refund',
    trackingCode: 'Tracking',
    accountTitle: 'Account & Preferences',
    accountSubtitle: 'Manage your profile details, notification alerts, saved shipping addresses, wishlist, and password security.',
    tabProfile: 'Profile & Alerts',
    tabAddresses: 'Shipping Addresses',
    tabWishlist: 'Wishlist',
    tabSecurity: 'Security',
    phoneLabel: 'Phone Number',
    preferredLangLabel: 'Preferred Interface Language',
    notifyOrdersLabel: 'Order & Shipment Notifications',
    notifyPromosLabel: 'Exclusive Offers & Promo Notifications',
    saveSettingsBtn: 'Save Changes',
    currentPasswordLabel: 'Current Password',
    newPasswordLabel: 'New Password (min 8 chars)',
    updatePasswordBtn: 'Update Password',
    addAddressTitle: 'Add New Shipping Address',
    addressLabelField: 'Label (e.g. Home, Office)',
    recipientField: 'Recipient Full Name',
    postalCodeField: 'Postal Code',
    defaultAddressBadge: 'Default',
    setDefaultLabel: 'Set as default checkout address',
    saveAddressBtn: 'Save Address',
    deleteBtn: 'Delete',
    vendorStudioTitle: 'Vendor Studio',
    vendorStudioSubtitle: 'Manage your storefront catalog, stock levels, customer shipments, payouts, and store policies.',
    vendorPendingBanner: 'Your studio is currently under review. Products will go live once approved.',
    vendorSuspendedBanner: 'Your studio is currently suspended. Contact marketplace support for assistance.',
    tabVendorOverview: 'Overview',
    tabVendorCatalog: 'Catalog & Stock',
    tabVendorOrders: 'Orders & Shipping',
    tabVendorFinance: 'Payouts & Ledger',
    tabVendorSettings: 'Store Settings',
    kpiNetBalance: 'Net Balance (90%)',
    kpiGrossSales: 'Gross Sales',
    kpiPlatformFees: 'Platform Fees (10%)',
    kpiRefunds: 'Refunded',
    lowStockAlertsTitle: 'Low Stock Alerts',
    addNewProduct: 'Publish New Product',
    editProduct: 'Edit Product',
    skuCode: 'SKU Code',
    productNameEn: 'Product Name (EN)',
    productNameAr: 'Product Name (AR)',
    categoryLabel: 'Category',
    priceUsd: 'Unit Price (USD)',
    initialStock: 'Initial Stock',
    uploadImageBtn: 'Upload Photo (PNG/JPG/WEBP)',
    uploadingImage: 'Uploading...',
    imageUrlLabel: 'Image Path / URL',
    productActive: 'Active in Shop',
    saveProduct: 'Save Product',
    cancelEdit: 'Cancel',
    productsInventory: 'Catalog & Inventory',
    newStockQty: 'Stock Qty',
    updateStockBtn: 'Update',
    vendorOrdersQueue: 'Orders & Fulfillment',
    startProcessing: 'Start Processing',
    markShipped: 'Ship Order',
    markDelivered: 'Mark Delivered',
    enterTrackingPlaceholder: 'Tracking code (e.g. TRK-902)',
    financialLedger: 'Payouts & Transactions',
    vendorSettingsTitle: 'Store Profile & Fulfillment Policies',
    supportEmailLabel: 'Customer Support Email',
    supportPhoneLabel: 'Support Phone',
    originCityLabel: 'Dispatch City',
    returnPolicyLabel: 'Return Window (Days)',
    shippingSlaLabel: 'Processing Time (Days)',
    acceptingOrdersLabel: 'Store Open & Accepting Orders',
    adminConsoleTitle: 'Admin Operations Suite',
    adminConsoleSubtitle: 'Full governance over marketplace users, studios, catalog moderation, orders, promotions, and global configuration.',
    tabAdminOverview: 'Overview',
    tabAdminUsers: 'Users & Access',
    tabAdminStudios: 'Studios',
    tabAdminCatalog: 'Catalog Moderation',
    tabAdminOrders: 'All Orders',
    tabAdminCoupons: 'Promo Codes',
    tabAdminSettings: 'Platform Settings',
    kpiGmv: 'Gross Merchandise Volume',
    kpiNetVolume: 'Net Volume',
    kpiPlatformRevenue: 'Platform Net Commission',
    kpiPendingVendors: 'Pending Approvals',
    infraHealthTitle: 'Platform Operations',
    platformOperational: 'System Status',
    vendorGovernanceTitle: 'Studio Approvals & Commissions',
    commissionRate: 'Commission',
    approveStore: 'Approve',
    suspendStore: 'Suspend',
    webhooksAuditTitle: 'Payment Activity Log',
    outboxQueueTitle: 'Order Notifications',
    releaseExpiredBtn: 'Release Expired Holds',
    footerSummary: '© 2026 SouqCore Marketplace. All rights reserved.',
    footerArchitecture: 'Verified Studios · Secure Checkout · Buyer Protection',
    customerRequiredNotice: 'Sign in as a Customer account to add items to your shopping bag.',
    previewBannerVendor: 'Storefront Preview Mode — You are viewing the live marketplace as a Vendor Studio. Buyer cart & purchase actions are hidden.',
    previewBannerAdmin: 'Storefront Preview Mode — You are viewing the live marketplace as Platform Admin. Buyer cart & purchase actions are hidden.',
    backToVendorStudio: 'Back to Vendor Studio',
    backToAdminConsole: 'Back to Admin Console',
    editInVendorStudio: 'Edit in Studio',
    previewRoleNote: 'Sign in with a Customer account to purchase items or write reviews.',
    prevPage: 'Previous',
    nextPage: 'Next',
    pageOf: 'Page {page} of {pages}'
  },
  ar: {
    brandTagline: 'سوق التصميم والحرف المختارة',
    navShop: 'المتجر',
    navPreviewShop: 'معاينة المتجر',
    navOrders: 'طلباتي',
    navCart: 'السلة',
    navAccount: 'حسابي',
    navVendorStudio: 'استوديو التاجر',
    navAdminConsole: 'لوحة الإدارة',
    navSystemControl: 'غرفة النظام',
    navSignIn: 'تسجيل الدخول',
    navSignOut: 'خروج',
    notificationsTitle: 'الإشعارات',
    markAllRead: 'تحديد الكل كمقروء',
    notificationsEmpty: 'لا توجد إشعارات جديدة حالياً.',
    heroEyebrow: 'متاجر مستقلة منتقاة بعناية',
    heroTitle: 'منتجات صُممت لتدوم، مباشرة من متاجر مستقلة.',
    heroSubtitle:
      'اكتشف الصوتيات الفاخرة وتجهيزات المكتب والعدسات والإضاءة المعمارية والقهوة المختصة من متاجر معتمدة في سلة تسوق واحدة مع حماية كاملة للمشتري.',
    heroExploreBtn: 'تصفح المجموعة',
    heroVendorBtn: 'تسجيل الدخول',
    statVendors: 'متاجر معتمدة',
    statProducts: 'منتجات مختارة',
    statPaymentSplit: 'حماية المشتري',
    studiosHeading: 'المتاجر المستقلة المعتمدة',
    studiosSubheading: 'تسوّق مباشرة من المتاجر والورش الموثقة',
    allVendors: 'كل المتاجر',
    allCategories: 'الكل',
    searchPlaceholder: 'ابحث باسم المنتج أو الرمز أو المتجر...',
    minPrice: 'من $',
    maxPrice: 'إلى $',
    inStockOnly: 'المتوفر فقط',
    sortBy: 'الترتيب',
    sortFeatured: 'المميزة',
    sortPriceAsc: 'السعر: من الأقل للأعلى',
    sortPriceDesc: 'السعر: من الأعلى للأقل',
    sortNewest: 'الأحدث',
    resetFilters: 'إعادة ضبط',
    showingResults: 'عرض {count} من أصل {total} منتج',
    noProductsTitle: 'لا توجد منتجات مطابقة',
    noProductsDesc: 'جرّب تعديل كلمات البحث أو الفئة أو نطاق السعر.',
    inStock: 'متوفر',
    lowStock: 'كمية محدودة',
    outOfStock: 'نفد المخزون',
    leftUnit: 'متبقي',
    reservedHold: 'محجوز',
    addToCart: 'أضف للسلة',
    adding: 'جاري الإضافة...',
    viewDetails: 'التفاصيل',
    backToCatalog: 'العودة للمتجر',
    quantity: 'الكمية',
    soldBy: 'يباع ويُشحن بواسطة',
    availableUnits: 'الوحدات المتاحة',
    lowStockThreshold: 'حد تنبيه النفاد',
    wishlistAdd: 'حفظ في المفضلة',
    wishlistSaved: 'محفوظ في المفضلة',
    reviewsHeading: 'تقييمات وآراء المشترين',
    writeReviewTitle: 'أضف تقييمك للمنتج',
    reviewSubmitBtn: 'نشر التقييم',
    verifiedPurchase: 'شراء موثّق',
    authTitle: 'مرحباً بك في سوق كور',
    authSubtitle: 'سجّل الدخول ببريدك الإلكتروني أو عبر Google، أو استكشف المتجر عبر حسابات التجربة بالأسفل.',
    tabLogin: 'تسجيل الدخول',
    tabRegisterCustomer: 'حساب عميل جديد',
    tabRegisterVendor: 'افتح متجرك',
    emailLabel: 'البريد الإلكتروني',
    passwordLabel: 'كلمة المرور',
    fullNameLabel: 'الاسم الكامل',
    storeSlugLabel: 'معرّف رابط المتجر (مثل: cairo-craft)',
    storeNameEnLabel: 'اسم المتجر (بالإنجليزية)',
    storeNameArLabel: 'اسم المتجر (بالعربية)',
    storeDescEnLabel: 'وصف المتجر (بالإنجليزية)',
    storeDescArLabel: 'وصف المتجر (بالعربية)',
    signInBtn: 'دخول',
    createAccountBtn: 'إنشاء حساب عميل',
    createVendorBtn: 'إرسال طلب فتح متجر',
    orContinueWith: 'أو المتابعة عبر Google',
    googleNotReady: 'جاري تجهيز زر تسجيل الدخول بـ Google...',
    demoTitle: 'دخول سريع · حسابات تجريبية',
    demoSubtitle: 'جرّب تجربة العميل أو استوديو التاجر أو لوحة الإدارة بنقرة واحدة.',
    demoPasswordHint: 'كلمات المرور التجريبية: Customer123! · Vendor123! · Admin123!',
    cartTitle: 'حقيبة التسوق',
    cartSubtitle: 'تُرتّب منتجاتك حسب كل متجر لشحن مباشر ومتابعة واضحة.',
    cartEmptyTitle: 'سلتك فارغة حالياً',
    cartEmptyDesc: 'تصفح الصوتيات وتجهيزات المكتب والعدسات والإضاءة والقهوة المختصة من متاجرنا.',
    browseProducts: 'تصفح المتجر',
    clearCart: 'إفراغ السلة',
    vendorSubtotal: 'مجموع المتجر الفرعي',
    orderSummary: 'ملخص الطلب والدفع',
    savedAddressSelect: 'اختر من عناوينك المحفوظة',
    shippingCity: 'المدينة',
    shippingAddress: 'عنوان التوصيل بالتفصيل',
    promoCodeLabel: 'كود الخصم (جرّب WELCOME10 أو SOUQ25)',
    applyPromoBtn: 'تطبيق',
    removePromoBtn: 'إزالة',
    promoDiscountLabel: 'خصم الكود الترويجي',
    paymentMethod: 'طريقة الدفع',
    paymobLabel: 'باي موب مصر Paymob (بطاقة · ج.م)',
    paymobDesc: 'ادفع بأمان بالجنيه المصري عبر بوابة Paymob المعتمدة.',
    paymobCardHint: 'بطاقة الاختبار: 4111 1111 1111 1111 · الانتهاء 12/29 · CVV 123',
    simulationLabel: 'بطاقة ائتمان / خصم (دولار)',
    simulationDesc: 'ادفع مباشرة ببطاقة Visa أو Mastercard عبر نموذج الدفع التجريبي الآمن.',
    checkoutSubmit: 'المتابعة للدفع',
    processingCheckout: 'جاري تجهيز الدفع...',
    cardPayTitle: 'بيانات البطاقة البنكية',
    cardPaySubtitle: 'أدخل بيانات بطاقتك لإتمام الطلب. منتجاتك محجوزة لك لمدة 15 دقيقة.',
    cardHolderLabel: 'اسم حامل البطاقة',
    cardNumberLabel: 'رقم البطاقة',
    cardExpiryLabel: 'تاريخ الانتهاء (MM/YY)',
    cardCvvLabel: 'رمز الأمان (CVV)',
    cardTestCardsHint: 'بطاقات تجريبية جاهزة (اضغط للتعبئة التلقائية):',
    cardFillApprove: 'بطاقة Visa ناجحة',
    cardFillDecline: 'بطاقة مرفوضة للتجربة',
    cardPayNowBtn: 'ادفع {amount}',
    cardProcessingBtn: 'جاري تأكيد الدفع...',
    cardCancelBackBtn: 'إلغاء والعودة للسلة',
    cardValidationError: 'يرجى إدخال اسم حامل البطاقة ورقم بطاقة صحيح (16 رقماً) وتاريخ انتهاء MM/YY ورمز CVV.',
    paymentCancelledNotice: 'لم تكتمل عملية الدفع. منتجاتك ما زالت محفوظة في سلتك.',
    paymentDeclinedNotice: 'تم رفض البطاقة. منتجاتك ما زالت محفوظة في سلتك — يمكنك المحاولة ببطاقة أخرى.',
    orderConfirmedTitle: 'تم تأكيد طلبك بنجاح',
    orderConfirmedSubtitle: 'شكراً لتسوقك من سوق كور. تم إرسال طلبك للمتاجر المختصة للبدء في التجهيز والشحن.',
    paymobRedirecting: 'جاري تحويلك لبوابة Paymob الآمنة...',
    paymobConfirmTitle: 'تأكيد عملية الدفع',
    paymobConfirmChecking: 'جاري تأكيد عملية الدفع مع Paymob...',
    paymobConfirmSuccess: 'تم تأكيد الدفع بنجاح! جاري تجهيز طلبك الآن من قبل المتاجر.',
    paymobConfirmFailed: 'لم تكتمل عملية الدفع. منتجاتك ما زالت محفوظة في سلتك.',
    returnToBag: 'العودة للسلة',
    goToMyOrders: 'عرض طلباتي',
    ordersTitle: 'طلباتي',
    ordersSubtitle: 'تابع حالة تجهيز وشحن كل طلب من المتاجر لحظة بلحظة.',
    ordersEmptyTitle: 'لا توجد طلبات بعد',
    ordersEmptyDesc: 'أتمم أول طلب لك من السلة لمتابعة الشحن والتوصيل هنا.',
    orderNumber: 'رقم الطلب',
    placedOn: 'تاريخ الإنشاء',
    reservationExpires: 'انتهاء الحجز',
    shippingTo: 'الشحن إلى',
    cancelOrder: 'إلغاء الطلب غير المدفوع',
    completePendingPay: 'إتمام الدفع',
    refundSubOrder: 'طلب استرداد مالي',
    trackingCode: 'رمز التتبع',
    accountTitle: 'إعدادات الحساب والتفضيلات',
    accountSubtitle: 'أدر بياناتك الشخصية، وتفضيلات الإشعارات، وعناوين الشحن، والمفضلة، وكلمة المرور.',
    tabProfile: 'الملف والتنبيهات',
    tabAddresses: 'عناوين التوصيل',
    tabWishlist: 'المفضلة',
    tabSecurity: 'الأمان وكلمة المرور',
    phoneLabel: 'رقم الهاتف',
    preferredLangLabel: 'لغة الواجهة المفضلة',
    notifyOrdersLabel: 'إشعارات الطلبات وتحديثات الشحن',
    notifyPromosLabel: 'إشعارات العروض وأكواد الخصم',
    saveSettingsBtn: 'حفظ التغييرات',
    currentPasswordLabel: 'كلمة المرور الحالية',
    newPasswordLabel: 'كلمة المرور الجديدة (8 أحرف على الأقل)',
    updatePasswordBtn: 'تحديث كلمة المرور',
    addAddressTitle: 'إضافة عنوان شحن جديد',
    addressLabelField: 'اسم العنوان (مثل: المنزل، العمل)',
    recipientField: 'اسم المستلم',
    postalCodeField: 'الرمز البريدي',
    defaultAddressBadge: 'افتراضي',
    setDefaultLabel: 'تعيين كعنوان افتراضي عند الدفع',
    saveAddressBtn: 'حفظ العنوان',
    deleteBtn: 'حذف',
    vendorStudioTitle: 'استوديو التاجر',
    vendorStudioSubtitle: 'أدر منتجات متجرك، ومستويات المخزون، وشحن الطلبات، وكشف الأرباح، وسياسات المتجر.',
    vendorPendingBanner: 'متجرك حالياً قيد مراجعة الإدارة. ستظهر منتجاتك في المتجر فور اعتماده.',
    vendorSuspendedBanner: 'تم تعليق هذا المتجر مؤقتاً. تواصل مع إدارة المنصة.',
    tabVendorOverview: 'نظرة عامة',
    tabVendorCatalog: 'المنتجات والمخزون',
    tabVendorOrders: 'الطلبات والشحن',
    tabVendorFinance: 'الأرباح وكشف الحساب',
    tabVendorSettings: 'إعدادات المتجر',
    kpiNetBalance: 'صافي الرصيد (90%)',
    kpiGrossSales: 'إجمالي المبيعات',
    kpiPlatformFees: 'عمولة المنصة (10%)',
    kpiRefunds: 'المستردات',
    lowStockAlertsTitle: 'تنبيهات انخفاض المخزون',
    addNewProduct: 'إضافة منتج جديد',
    editProduct: 'تعديل المنتج',
    skuCode: 'رمز المنتج',
    productNameEn: 'اسم المنتج (بالإنجليزية)',
    productNameAr: 'اسم المنتج (بالعربية)',
    categoryLabel: 'الفئة',
    priceUsd: 'السعر (دولار)',
    initialStock: 'الكمية الأولية',
    uploadImageBtn: 'رفع صورة (PNG/JPG/WEBP)',
    uploadingImage: 'جاري الرفع...',
    imageUrlLabel: 'مسار / رابط الصورة',
    productActive: 'نشط في المتجر',
    saveProduct: 'حفظ المنتج',
    cancelEdit: 'إلغاء',
    productsInventory: 'المنتجات والمخزون',
    newStockQty: 'الكمية',
    updateStockBtn: 'تحديث',
    vendorOrdersQueue: 'طلبات متجرك وتجهيز الشحن',
    startProcessing: 'بدء التجهيز',
    markShipped: 'تأكيد الشحن',
    markDelivered: 'تم التسليم',
    enterTrackingPlaceholder: 'رقم التتبع (مثل: TRK-902)',
    financialLedger: 'كشف الحسابات والمدفوعات',
    vendorSettingsTitle: 'بيانات المتجر وسياسات الشحن والاسترجاع',
    supportEmailLabel: 'بريد خدمة العملاء',
    supportPhoneLabel: 'هاتف الدعم',
    originCityLabel: 'مدينة الشحن',
    returnPolicyLabel: 'مدة الاسترجاع (أيام)',
    shippingSlaLabel: 'مدة التجهيز (أيام)',
    acceptingOrdersLabel: 'المتجر مفتوح ويستقبل الطلبات',
    adminConsoleTitle: 'منظومة إدارة المنصة الشاملة',
    adminConsoleSubtitle: 'تحكم كامل في المستخدمين، المتاجر، مراجعة المنتجات، جميع الطلبات، أكواد الخصم، وإعدادات المنصة.',
    tabAdminOverview: 'نظرة عامة',
    tabAdminUsers: 'المستخدمون والصلاحيات',
    tabAdminStudios: 'المتاجر والعمولات',
    tabAdminCatalog: 'مراجعة الكتالوج',
    tabAdminOrders: 'كل الطلبات',
    tabAdminCoupons: 'أكواد الخصم',
    tabAdminSettings: 'إعدادات المنصة',
    kpiGmv: 'إجمالي المبيعات',
    kpiNetVolume: 'صافي التداول',
    kpiPlatformRevenue: 'صافي عمولة المنصة',
    kpiPendingVendors: 'متاجر بانتظار الاعتماد',
    infraHealthTitle: 'حالة تشغيل المنصة',
    platformOperational: 'حالة النظام',
    vendorGovernanceTitle: 'مراجعة المتاجر والعمولات',
    commissionRate: 'العمولة',
    approveStore: 'اعتماد',
    suspendStore: 'تعليق',
    webhooksAuditTitle: 'سجل عمليات الدفع',
    outboxQueueTitle: 'إشعارات الطلبات',
    releaseExpiredBtn: 'تحرير الحجوزات المنتهية',
    footerSummary: '© 2026 سوق كور. جميع الحقوق محفوظة.',
    footerArchitecture: 'متاجر معتمدة · دفع آمن · حماية المشتري',
    customerRequiredNotice: 'سجّل الدخول بحساب عميل لإضافة المنتجات إلى سلة المشتريات.',
    previewBannerVendor: 'وضع معاينة المتجر — تتصفح السوق حالياً بحساب التاجر، لذا أزرار السلة والشراء مخفية.',
    previewBannerAdmin: 'وضع معاينة المتجر — تتصفح السوق حالياً بحساب الإدارة، لذا أزرار السلة والشراء مخفية.',
    backToVendorStudio: 'العودة لاستوديو التاجر',
    backToAdminConsole: 'العودة للوحة الإدارة',
    editInVendorStudio: 'تعديل في الاستوديو',
    previewRoleNote: 'لشراء المنتجات أو كتابة تقييم، سجّل الدخول بحساب عميل.',
    prevPage: 'السابق',
    nextPage: 'التالي',
    pageOf: 'صفحة {page} من {pages}'
  }
};

export const CATEGORY_LABELS: Record<string, { en: string; ar: string }> = {
  Audio: { en: 'Audio', ar: 'الصوتيات' },
  Workspace: { en: 'Workspace', ar: 'تجهيز المكتب' },
  Optics: { en: 'Optics', ar: 'البصريات والكاميرات' },
  Lighting: { en: 'Lighting', ar: 'الإضاءة' },
  Coffee: { en: 'Coffee', ar: 'القهوة المختصة' }
};

export const STATUS_LABELS: Record<string, { en: string; ar: string }> = {
  Pending: { en: 'Pending', ar: 'قيد المراجعة' },
  Approved: { en: 'Approved', ar: 'معتمد' },
  Suspended: { en: 'Suspended', ar: 'موقوف' },
  Reserved: { en: 'Reserved', ar: 'محجوز للدفع' },
  Paid: { en: 'Paid', ar: 'مدفوع' },
  Processing: { en: 'Processing', ar: 'قيد التجهيز' },
  Shipped: { en: 'Shipped', ar: 'تم الشحن' },
  Delivered: { en: 'Delivered', ar: 'تم التسليم' },
  Completed: { en: 'Completed', ar: 'مكتمل' },
  Cancelled: { en: 'Cancelled', ar: 'ملغي' },
  Refunded: { en: 'Refunded', ar: 'مسترد' },
  PendingApproval: { en: 'Refund Pending', ar: 'استرداد قيد الموافقة' },
  Rejected: { en: 'Declined', ar: 'مرفوض' },
  SaleCredit: { en: 'Sale Credit', ar: 'إيداع بيع' },
  PlatformFee: { en: 'Platform Fee', ar: 'عمولة منصة' },
  RefundReversal: { en: 'Refund Reversal', ar: 'عكس استرداد' },
  PlatformFeeReversal: { en: 'Fee Reversal', ar: 'استرداد عمولة' }
};

export const ERROR_CODE_LABELS: Record<string, { en: string; ar: string }> = {
  INVALID_CREDENTIALS: { en: 'Invalid email or password.', ar: 'البريد الإلكتروني أو كلمة المرور غير صحيحة.' },
  EMAIL_EXISTS: { en: 'This email is already registered.', ar: 'هذا البريد الإلكتروني مسجل مسبقاً.' },
  SLUG_EXISTS: { en: 'This store URL slug is already taken.', ar: 'معرّف رابط المتجر مستخدم مسبقاً.' },
  SKU_EXISTS: { en: 'This SKU code already exists.', ar: 'رمز SKU هذا موجود بالفعل.' },
  STOCK_INSUFFICIENT: { en: 'Insufficient stock available for this quantity.', ar: 'الكمية المطلوبة تتجاوز المخزون المتاح حالياً.' },
  CONCURRENCY_CONFLICT: { en: 'Stock updated concurrently — please retry.', ar: 'حدث تحديث متزامن للمخزون، يرجى المحاولة مجدداً.' },
  VENDOR_NOT_APPROVED: { en: 'Store must be approved by Admin first.', ar: 'يجب اعتماد المتجر من الإدارة أولاً.' },
  ROLE_FORBIDDEN: { en: 'Your current account role cannot perform this action.', ar: 'صلاحيات حسابك الحالي لا تسمح بهذا الإجراء.' },
  AUTH_REQUIRED: { en: 'Please sign in to continue.', ar: 'يرجى تسجيل الدخول للمتابعة.' },
  RATE_LIMIT_EXCEEDED: { en: 'Too many requests — please wait a moment.', ar: 'تم تجاوز حد الطلبات المسموح، انتظر قليلاً ثم أعد المحاولة.' },
  PAYMOB_HMAC_INVALID: { en: 'Paymob signature verification failed.', ar: 'فشل التحقق من التوقيع الأمني لبوابة Paymob.' },
  GOOGLE_TOKEN_INVALID: { en: 'Google sign-in could not be verified.', ar: 'تعذر التحقق من حساب Google.' },
  VALIDATION_FAILED: { en: 'Please review the highlighted input fields.', ar: 'يرجى مراجعة الحقول المدخلة والتأكد من صحتها.' },
  COUPON_NOT_FOUND: { en: 'Promo code was not found.', ar: 'كود الخصم غير موجود.' },
  COUPON_INACTIVE: { en: 'This promo code is no longer active.', ar: 'كود الخصم هذا غير نشط حالياً.' },
  COUPON_EXPIRED: { en: 'This promo code has expired.', ar: 'انتهت صلاحية كود الخصم.' },
  COUPON_MINIMUM_NOT_MET: { en: 'Minimum order amount for this promo code is not met yet.', ar: 'إجمالي الطلب أقل من الحد الأدنى المطلوب لهذا الكود.' },
  VENDOR_PAUSED: { en: 'This studio is temporarily paused and not accepting orders.', ar: 'هذا المتجر متوقف مؤقتاً عن استقبال الطلبات حالياً.' },
  MAINTENANCE_MODE: { en: 'Checkout is paused during scheduled maintenance.', ar: 'إتمام الطلبات متوقف مؤقتاً أثناء صيانة النظام.' },
  REGISTRATION_PAUSED: { en: 'New registrations are temporarily paused.', ar: 'تسجيل الحسابات الجديدة متوقف مؤقتاً حالياً.' },
  PROMOS_DISABLED: { en: 'Promo codes are currently disabled.', ar: 'أكواد الخصم معطلة حالياً.' },
  REVIEWS_DISABLED: { en: 'Product reviews are currently disabled.', ar: 'تقييمات المنتجات متوقفة حالياً.' },
  PROVIDER_DISABLED: { en: 'This payment gateway is currently disabled.', ar: 'بوابة الدفع هذه متوقفة حالياً.' },
  USER_INACTIVE: { en: 'This account has been deactivated.', ar: 'تم إيقاف هذا الحساب من قبل الإدارة.' },
  USER_NOT_FOUND: { en: 'User account was not found.', ar: 'تعذر العثور على الحساب.' },
  REFRESH_TOKEN_MISSING: { en: 'Your session expired. Please sign in again.', ar: 'انتهت جلستك، يرجى تسجيل الدخول مجدداً.' },
  GOOGLE_ACCOUNT_MISMATCH: { en: 'Google identity does not match this linked account.', ar: 'حساب Google لا يطابق الحساب المرتبط بهذا البريد.' },
  GOOGLE_LINK_FORBIDDEN: { en: 'Staff and vendor accounts must sign in with email and password.', ar: 'يجب على حسابات التجار والإدارة الدخول بالبريد وكلمة المرور.' },
  ADDRESS_NOT_FOUND: { en: 'Shipping address was not found.', ar: 'لم يتم العثور على عنوان الشحن.' },
  ADDRESS_OWNERSHIP_DENIED: { en: 'You cannot modify another user’s address.', ar: 'لا يمكنك تعديل عنوان مستخدم آخر.' },
  NOTIFICATION_NOT_FOUND: { en: 'Notification was not found.', ar: 'لم يتم العثور على الإشعار.' },
  NOTIFICATION_OWNERSHIP_DENIED: { en: 'You cannot modify another user’s notification.', ar: 'لا يمكنك تعديل إشعار مستخدم آخر.' },
  CANNOT_SUSPEND_SELF: { en: 'You cannot deactivate your own admin account.', ar: 'لا يمكنك تعطيل حساب الإدارة الخاص بك.' },
  PRODUCT_NOT_FOUND: { en: 'Product was not found.', ar: 'لم يتم العثور على المنتج.' },
  PRODUCT_INACTIVE: { en: 'This product is currently unavailable.', ar: 'هذا المنتج غير متاح حالياً.' },
  PRODUCT_OWNERSHIP_DENIED: { en: 'You can only manage products in your own studio.', ar: 'يمكنك إدارة منتجات متجرك فقط.' },
  VENDOR_NOT_FOUND: { en: 'Studio was not found.', ar: 'لم يتم العثور على المتجر.' },
  VENDOR_OWNERSHIP_DENIED: { en: 'You do not have permission to manage this studio.', ar: 'ليست لديك صلاحية إدارة هذا المتجر.' },
  INVENTORY_NOT_FOUND: { en: 'Inventory record was not found.', ar: 'لم يتم العثور على سجل المخزون.' },
  CART_EMPTY: { en: 'Your shopping bag is empty.', ar: 'سلة التسوق فارغة.' },
  CART_NOT_FOUND: { en: 'Shopping bag was not found.', ar: 'لم يتم العثور على سلة التسوق.' },
  CART_ITEM_NOT_FOUND: { en: 'Item is no longer in your bag.', ar: 'المنتج غير موجود في السلة.' },
  CART_MAX_QTY_EXCEEDED: { en: 'Maximum allowed quantity per item exceeded.', ar: 'تم تجاوز الحد الأقصى للكمية المسموحة لهذا المنتج.' },
  STOCK_LOCK_CONTENTION: { en: 'Another shopper is checking out this item — please retry.', ar: 'هناك طلب متزامن على هذا المنتج، يرجى المحاولة مرة أخرى.' },
  ORDER_NOT_FOUND: { en: 'Order was not found.', ar: 'لم يتم العثور على الطلب.' },
  ORDER_BUSY: { en: 'This order is currently being updated — please try again in a moment.', ar: 'جاري تحديث حالة هذا الطلب حالياً، يرجى المحاولة بعد لحظات.' },
  VENDOR_ORDER_NOT_FOUND: { en: 'Vendor sub-order was not found.', ar: 'لم يتم العثور على الطلب الفرعي.' },
  ORDER_CANNOT_CANCEL: { en: 'This order can no longer be cancelled.', ar: 'لا يمكن إلغاء هذا الطلب في حالته الحالية.' },
  ORDER_INVALID_TRANSITION: { en: 'Order status cannot be updated in this state.', ar: 'لا يمكن تغيير حالة الطلب من وضعه الحالي.' },
  SUBORDER_INVALID_TRANSITION: { en: 'Sub-order cannot move to the requested status.', ar: 'لا يمكن نقل الطلب الفرعي إلى الحالة المطلوبة.' },
  ORDER_OWNERSHIP_DENIED: { en: 'You can only manage your own orders.', ar: 'يمكنك إدارة طلباتك فقط.' },
  SIMULATION_DISABLED: { en: 'Payment simulation is disabled in this environment.', ar: 'محاكاة الدفع معطلة في هذه البيئة.' },
  NOT_SIMULATED_PAYMENT: { en: 'This order uses a real payment gateway and cannot be simulated.', ar: 'هذا الطلب مرتبط ببوابة دفع حقيقية ولا يمكن محاكاته.' },
  PAYMOB_NOT_CONFIGURED: { en: 'Paymob checkout is not configured.', ar: 'بوابة Paymob غير مهيأة حالياً.' },
  PAYMOB_CURRENCY_MISMATCH: { en: 'Paymob settlement currency did not match.', ar: 'عملة التسوية في Paymob غير مطابقة.' },
  INVALID_RETURN_URL: { en: 'Checkout return URL is not permitted.', ar: 'رابط العودة بعد الدفع غير مصرح به.' },
  UNSUPPORTED_PAYMENT_PROVIDER: { en: 'Selected payment gateway is not supported.', ar: 'بوابة الدفع المختارة غير مدعومة.' },
  IDEMPOTENCY_PAYLOAD_MISMATCH: { en: 'Duplicate request with different order details.', ar: 'تم إرسال طلب مكرر ببيانات مختلفة.' },
  COUPON_EXISTS: { en: 'A promo code with this name already exists.', ar: 'يوجد كود خصم بنفس الاسم مسبقاً.' },
  COUPON_CODE_REQUIRED: { en: 'Please enter a promo code.', ar: 'يرجى إدخال كود الخصم.' },
  REFUND_ALREADY_PENDING: { en: 'A refund request is already awaiting approval for this sub-order.', ar: 'يوجد طلب استرداد بانتظار الموافقة بالفعل لهذا الطلب.' },
  REFUND_REQUEST_NOT_PENDING: { en: 'There is no pending refund approval request on this sub-order.', ar: 'لا يوجد طلب استرداد معلق لهذا الطلب.' },
  REFUND_APPROVAL_NOT_REQUIRED: { en: 'Orders before shipment can be refunded immediately without approval.', ar: 'الطلبات قبل الشحن تسترد فوراً بدون الحاجة لموافقة.' },
  BAD_REQUEST: { en: 'The request could not be processed. Check your input.', ar: 'تعذر معالجة الطلب، يرجى التحقق من البيانات.' },
  INTERNAL_ERROR: { en: 'A temporary server error occurred. Please try again.', ar: 'حدث خطأ مؤقت في الخادم، يرجى المحاولة مجدداً.' }
};
