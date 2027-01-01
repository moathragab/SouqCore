import 'package:intl/intl.dart';

class SouqI18n {
  final bool isArabic;
  const SouqI18n(this.isArabic);

  String pick(String en, String ar) => isArabic && ar.trim().isNotEmpty ? ar : en;

  String categoryLabel(String category) {
    switch (category) {
      case 'Audio':
        return pick('Audio', 'الصوتيات');
      case 'Workspace':
        return pick('Workspace', 'تجهيزات المكتب');
      case 'Optics':
        return pick('Optics', 'العدسات والكاميرات');
      case 'Lighting':
        return pick('Lighting', 'الإضاءة');
      case 'Coffee':
        return pick('Coffee', 'القهوة المختصة');
      default:
        return category;
    }
  }

  String roleLabel(String role) {
    switch (role) {
      case 'Customer':
        return pick('Customer', 'عميل');
      case 'Vendor':
        return pick('Vendor', 'تاجر');
      case 'Admin':
        return pick('Admin', 'إدارة');
      default:
        return role;
    }
  }

  String statusLabel(String status) {
    switch (status) {
      case 'Pending':
        return pick('Pending Review', 'قيد المراجعة');
      case 'Approved':
        return pick('Approved', 'معتمد');
      case 'Suspended':
        return pick('Suspended', 'معلّق');
      case 'Reserved':
        return pick('Reserved Hold', 'محجوز للدفع');
      case 'Paid':
        return pick('Paid', 'مدفوع');
      case 'Processing':
        return pick('Processing', 'قيد التجهيز');
      case 'Shipped':
        return pick('Shipped', 'تم الشحن');
      case 'Delivered':
        return pick('Delivered', 'تم التسليم');
      case 'Completed':
        return pick('Completed', 'مكتمل');
      case 'Cancelled':
        return pick('Cancelled', 'ملغي');
      case 'Refunded':
        return pick('Refunded', 'مسترد');
      case 'PendingApproval':
        return pick('Refund Pending', 'استرداد قيد الموافقة');
      case 'Rejected':
        return pick('Declined', 'مرفوض');
      default:
        return status;
    }
  }

  String formatUsd(num amount) => '\$${amount.toStringAsFixed(2)}';

  String formatEgp(num amountUsd, num rate) {
    final egp = (amountUsd * rate).toStringAsFixed(2);
    return isArabic ? '$egp ج.م' : '$egp EGP';
  }

  /// Always renders Western Arabic digits (0-9) cleanly in both EN and AR.
  String formatDate(DateTime? dt) {
    if (dt == null) return '—';
    return DateFormat('yyyy-MM-dd · HH:mm', 'en_US').format(dt.toLocal());
  }

  String resolveError(String code, String fallbackDetail) {
    switch (code) {
      case 'INVALID_CREDENTIALS':
        return pick('Invalid email or password.', 'البريد الإلكتروني أو كلمة المرور غير صحيحة.');
      case 'EMAIL_EXISTS':
        return pick('This email is already registered.', 'هذا البريد الإلكتروني مسجل مسبقاً.');
      case 'USER_INACTIVE':
        return pick('This account has been deactivated.', 'تم تعطيل هذا الحساب.');
      case 'STOCK_INSUFFICIENT':
      case 'INSUFFICIENT_STOCK':
        return pick('Not enough units in stock.', 'الكمية المتاحة في المخزون غير كافية.');
      case 'CONCURRENCY_CONFLICT':
      case 'STOCK_LOCK_CONTENTION':
        return pick('Another buyer just reserved the last unit. Retry in a moment.', 'قام مشترٍ آخر بحجز آخر قطعة للتو. أعد المحاولة بعد لحظات.');
      case 'ORDER_BUSY':
        return pick('This order is currently being updated. Please try again in a moment.', 'جاري تحديث حالة هذا الطلب حالياً، يرجى المحاولة بعد لحظات.');
      case 'VENDOR_PAUSED':
        return pick('This studio is temporarily paused and not accepting orders.', 'هذا المتجر متوقف مؤقتاً عن استقبال الطلبات حالياً.');
      case 'MAINTENANCE_MODE':
        return pick('Checkout is paused during scheduled maintenance.', 'إتمام الطلبات متوقف مؤقتاً أثناء صيانة النظام.');
      case 'REGISTRATION_PAUSED':
        return pick('New registrations are temporarily paused.', 'تسجيل الحسابات الجديدة متوقف مؤقتاً حالياً.');
      case 'PROMOS_DISABLED':
        return pick('Promo codes are currently disabled.', 'أكواد الخصم معطلة حالياً.');
      case 'REVIEWS_DISABLED':
        return pick('Product reviews are currently disabled.', 'تقييمات المنتجات متوقفة حالياً.');
      case 'PROVIDER_DISABLED':
        return pick('This payment gateway is currently disabled.', 'بوابة الدفع هذه متوقفة حالياً.');
      case 'SIMULATION_DISABLED':
        return pick('Demo card simulation is disabled.', 'محاكاة البطاقة معطلة حالياً.');
      case 'NOT_SIMULATED_PAYMENT':
        return pick('This order uses a real payment gateway and cannot be simulated.', 'هذا الطلب مرتبط ببوابة دفع حقيقية ولا يمكن محاكاته.');
      case 'COUPON_NOT_FOUND':
        return pick('Promo code was not found.', 'كود الخصم غير موجود.');
      case 'COUPON_INACTIVE':
        return pick('This promo code is no longer active.', 'كود الخصم هذا غير نشط حالياً.');
      case 'COUPON_EXPIRED':
        return pick('This promo code has expired.', 'انتهت صلاحية كود الخصم.');
      case 'COUPON_MINIMUM_NOT_MET':
        return pick('Order subtotal is below the minimum for this promo code.', 'إجمالي الطلب أقل من الحد الأدنى المطلوب لهذا الكود.');
      case 'RATE_LIMIT_EXCEEDED':
        return pick('Too many requests. Please wait a moment and retry.', 'تم تجاوز حد الطلبات المسموح، انتظر قليلاً ثم أعد المحاولة.');
      case 'PAYMOB_HMAC_INVALID':
        return pick('Paymob signature verification failed.', 'فشل التحقق من التوقيع الأمني لبوابة Paymob.');
      case 'PAYMOB_CURRENCY_MISMATCH':
        return pick('Paymob settlement currency did not match.', 'عملة التسوية في Paymob غير مطابقة.');
      case 'INVALID_RETURN_URL':
        return pick('Checkout return URL is not permitted.', 'رابط العودة بعد الدفع غير مصرح به.');
      case 'REFUND_ALREADY_PENDING':
        return pick('A refund request is already awaiting approval.', 'يوجد طلب استرداد بانتظار الموافقة بالفعل.');
      case 'REFUND_REQUEST_NOT_PENDING':
        return pick('No pending refund request was found.', 'لا يوجد طلب استرداد معلق.');
      case 'REFUND_APPROVAL_NOT_REQUIRED':
        return pick('Orders before shipment refund immediately without approval.', 'الطلبات قبل الشحن تسترد فوراً بدون الحاجة لموافقة.');
      case 'GOOGLE_TOKEN_INVALID':
        return pick('Google sign-in could not be verified.', 'تعذر التحقق من حساب Google.');
      case 'GOOGLE_ACCOUNT_MISMATCH':
        return pick('Google identity does not match this linked account.', 'حساب Google لا يطابق الحساب المرتبط بهذا البريد.');
      case 'GOOGLE_LINK_FORBIDDEN':
        return pick('Please sign in with your email and password.', 'يرجى تسجيل الدخول بالبريد الإلكتروني وكلمة المرور.');
      case 'AUTH_REQUIRED':
      case 'REFRESH_TOKEN_MISSING':
      case 'SESSION_EXPIRED':
        return pick('Your session expired. Please sign in again.', 'انتهت الجلسة، يرجى تسجيل الدخول مجدداً.');
      case 'ROLE_FORBIDDEN':
        return pick('Your account role cannot perform this action.', 'صلاحيات حسابك لا تسمح بهذا الإجراء.');
      case 'VALIDATION_FAILED':
        return fallbackDetail.isNotEmpty
            ? (isArabic ? 'يرجى مراجعة الحقول المدخلة ($fallbackDetail)' : fallbackDetail)
            : pick('Please check your input fields.', 'يرجى مراجعة الحقول المدخلة.');
      case 'NETWORK_TIMEOUT':
        return pick('Connection timed out. Please try again.', 'انتهت مهلة الاتصال بالخادم، يرجى المحاولة مجدداً.');
      case 'NETWORK_ERROR':
        return pick('Unable to reach SouqCore right now. Check your connection.', 'تعذر الاتصال بخادم SouqCore حالياً، تحقق من اتصالك.');
      case 'MOBILE_CUSTOMER_ONLY':
        return pick(
          'SouqCore Mobile is exclusively for shoppers (Customer accounts). Use the SouqCore Web Portal for Vendor or Admin access.',
          'تطبيق الجوال مخصص للمشتري (حسابات العملاء) فقط. يرجى استخدام منصة الويب لحسابات التاجر أو الإدارة.',
        );
      default:
        return fallbackDetail.isNotEmpty
            ? fallbackDetail
            : pick('Something went wrong. Please try again.', 'حدث خطأ غير متوقع. يرجى المحاولة مرة أخرى.');
    }
  }
}
