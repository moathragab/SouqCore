import 'dart:async';
import 'package:material_ui/material_ui.dart';
import '../core/api_client.dart';
import '../core/app_state.dart';
import '../core/models.dart';
import '../core/paymob_webview.dart';
import '../core/theme.dart';
import '../widgets/souq_widgets.dart';

/// Google-style modal bottom sheet hosting Paymob Unified Checkout cleanly inside the app.
class PaymobCheckoutScreen extends StatefulWidget {
  final SouqAppState state;
  final CheckoutResponse checkout;

  const PaymobCheckoutScreen({
    super.key,
    required this.state,
    required this.checkout,
  });

  static Future<bool?> show(
    BuildContext context, {
    required SouqAppState state,
    required CheckoutResponse checkout,
  }) {
    return showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      enableDrag: false,
      useSafeArea: true,
      backgroundColor: SouqColors.bgCanvas,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (ctx) => FractionallySizedBox(
        heightFactor: 0.92,
        child: PaymobCheckoutScreen(state: state, checkout: checkout),
      ),
    );
  }

  @override
  State<PaymobCheckoutScreen> createState() => _PaymobCheckoutScreenState();
}

class _PaymobCheckoutScreenState extends State<PaymobCheckoutScreen> {
  late Timer _countdownTimer;
  VoidCallback? _popupDispose;
  int _secondsRemaining = 900;
  double _progress = 0.08;
  bool _verifying = false;
  String? _loadError;
  Map<String, String>? _pendingConfirmParams;
  int _webViewEpoch = 0;

  @override
  void initState() {
    super.initState();
    final expires = widget.checkout.order.reservationExpiresAtUtc;
    if (expires != null) {
      final diff = expires.toUtc().difference(DateTime.now().toUtc()).inSeconds;
      if (diff > 0) _secondsRemaining = diff;
    }
    _countdownTimer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (!mounted) return;
      if (_secondsRemaining > 0) {
        setState(() => _secondsRemaining--);
      }
    });

    final url = widget.checkout.checkoutUrl ?? '';
    if (!supportsEmbeddedPaymobWebView && supportsPopupPaymobWindow && url.isNotEmpty) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _launchPopup();
      });
    }
  }

  @override
  void dispose() {
    _countdownTimer.cancel();
    _popupDispose?.call();
    super.dispose();
  }

  void _launchPopup() {
    final url = widget.checkout.checkoutUrl ?? '';
    if (url.isEmpty) return;
    _popupDispose?.call();
    _popupDispose = openPaymobPopup(url, (params) {
      if (mounted && !_verifying) {
        _verifyCallback(params);
      }
    });
  }

  String _formatClock(int totalSec) {
    final m = (totalSec ~/ 60).toString().padLeft(2, '0');
    final s = (totalSec % 60).toString().padLeft(2, '0');
    return '$m:$s';
  }

  Future<void> _verifyCallback(Map<String, String> params) async {
    final t = widget.state.t;
    setState(() {
      _verifying = true;
      _loadError = null;
      _pendingConfirmParams = params;
    });

    try {
      final result = await widget.state.api.confirmPaymob(params);
      await widget.state.refreshCart();
      await widget.state.refreshNotifications();
      widget.state.bumpOrderRefresh();
      if (!mounted) return;
      final isLateRefund = result.latePaymentRefundTriggered;
      final isPending = result.eventType.contains('pending');
      final isConfirmed = result.succeeded && !isLateRefund && !isPending;
      showSouqToast(
        context,
        isLateRefund
            ? t.pick(
                'Stock hold expired before settlement — an automatic refund was initiated.',
                'انتهت مهلة الحجز قبل وصول التأكيد — تم إطلاق استرداد تلقائي لحماية مبلغك.',
              )
            : isPending
                ? t.pick(
                    'Payment is still pending confirmation. Your order will update automatically.',
                    'عملية الدفع قيد التأكيد وسيتم تحديث الطلب تلقائياً.',
                  )
                : isConfirmed
                    ? t.pick('Paymob payment confirmed! Order placed.', 'تم تأكيد دفع Paymob بنجاح!')
                    : t.pick(
                        'Payment was declined or cancelled. Reserved stock released.',
                        'تم رفض الدفع أو إلغاؤه وتحرير المخزون.',
                      ),
        tone: isConfirmed ? SouqToastTone.success : SouqToastTone.warning,
      );
      Navigator.of(context).pop(isConfirmed);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _verifying = false;
        _loadError = t.resolveError(e.code, e.message);
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _verifying = false;
        _loadError = t.resolveError('NETWORK_ERROR', '');
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = widget.state.t;
    final order = widget.checkout.order;
    final checkoutUrl = widget.checkout.checkoutUrl ?? '';
    final embedded = supportsEmbeddedPaymobWebView && checkoutUrl.isNotEmpty;

    return Directionality(
      textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
      child: ClipRRect(
        borderRadius: const BorderRadius.vertical(top: Radius.circular(24)),
        child: Scaffold(
          backgroundColor: SouqColors.bgCanvas,
          body: Column(
            children: [
              const SizedBox(height: 8),
              Container(
                width: 40,
                height: 4,
                decoration: BoxDecoration(
                  color: SouqColors.borderStrong,
                  borderRadius: BorderRadius.circular(999),
                ),
              ),
              Padding(
                padding: const EdgeInsets.fromLTRB(12, 8, 8, 6),
                child: Row(
                  children: [
                    SouqLogoEmblem(size: 30),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Wrap(
                        spacing: 8,
                        runSpacing: 4,
                        crossAxisAlignment: WrapCrossAlignment.center,
                        children: [
                          Text(
                            t.pick('Paymob Checkout', 'الدفع عبر Paymob'),
                            style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                          ),
                          SouqBadge(
                            label: _formatClock(_secondsRemaining),
                            tone: SouqBadgeTone.terracotta,
                          ),
                        ],
                      ),
                    ),
                    if (embedded)
                      IconButton(
                        tooltip: t.pick('Reload', 'إعادة التحميل'),
                        onPressed: _verifying
                            ? null
                            : () => setState(() {
                                  _loadError = null;
                                  _progress = 0.08;
                                  _webViewEpoch++;
                                }),
                        icon: const Icon(Icons.refresh_rounded, size: 20),
                      ),
                    IconButton(
                      icon: const Icon(Icons.close_rounded),
                      onPressed: _verifying ? null : () => Navigator.of(context).pop(false),
                    ),
                  ],
                ),
              ),
              if (embedded && _progress < 1.0 && !_verifying)
                LinearProgressIndicator(
                  value: _progress,
                  minHeight: 3,
                  backgroundColor: SouqColors.borderSubtle,
                  color: SouqColors.brandPrimary,
                ),
              Container(
                width: double.infinity,
                padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 10),
                decoration: const BoxDecoration(
                  color: SouqColors.bgSurface,
                  border: Border(
                    top: BorderSide(color: SouqColors.borderSubtle),
                    bottom: BorderSide(color: SouqColors.borderSubtle),
                  ),
                ),
                child: Wrap(
                  alignment: WrapAlignment.spaceBetween,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  spacing: 8,
                  runSpacing: 6,
                  children: [
                    SouqBadge(label: order.orderNumber, tone: SouqBadgeTone.green),
                    Wrap(
                      spacing: 6,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        Text(
                          t.formatUsd(order.totalAmount),
                          style: const TextStyle(
                            fontWeight: FontWeight.w800,
                            color: SouqColors.brandPrimary,
                            fontSize: 14,
                          ),
                        ),
                        Text(
                          '· ${t.formatEgp(order.totalAmount, widget.state.config.usdToEgpRate)}',
                          style: const TextStyle(
                            fontWeight: FontWeight.w700,
                            color: SouqColors.inkSecondary,
                            fontSize: 13,
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
              Expanded(
                child: Stack(
                  children: [
                    if (embedded && _loadError == null)
                      KeyedSubtree(
                        key: ValueKey('paymob-$_webViewEpoch'),
                        child: buildPaymobEmbeddedWebView(
                          checkoutUrl: checkoutUrl,
                          returnUrlPrefix: paymobMobileReturnUrl,
                          onProgress: (p) {
                            if (mounted) setState(() => _progress = p);
                          },
                          onCallbackUrlReached: _verifyCallback,
                          onLoadError: (msg) {
                            if (mounted) setState(() => _loadError = msg);
                          },
                        ),
                      )
                    else if (_loadError != null)
                      Center(
                        child: Padding(
                          padding: const EdgeInsets.all(24),
                          child: SouqSectionCard(
                            padding: const EdgeInsets.all(20),
                            child: Column(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                const Icon(
                                  Icons.wifi_tethering_error_rounded,
                                  size: 40,
                                  color: SouqColors.statusDanger,
                                ),
                                const SizedBox(height: 10),
                                Text(
                                  _loadError!,
                                  textAlign: TextAlign.center,
                                  style: const TextStyle(color: SouqColors.inkSecondary),
                                ),
                                const SizedBox(height: 14),
                                ElevatedButton.icon(
                                  onPressed: () {
                                    if (_pendingConfirmParams != null) {
                                      _verifyCallback(_pendingConfirmParams!);
                                    } else {
                                      setState(() {
                                        _loadError = null;
                                        _progress = 0.08;
                                        _webViewEpoch++;
                                      });
                                    }
                                  },
                                  icon: const Icon(Icons.refresh_rounded, size: 18),
                                  label: Text(t.pick('Retry', 'إعادة المحاولة')),
                                ),
                              ],
                            ),
                          ),
                        ),
                      )
                    else
                      _WebPopupPaymobView(
                        state: widget.state,
                        onOpenPopup: _launchPopup,
                        onDone: () => Navigator.of(context).pop(true),
                      ),
                    if (_verifying)
                      ColoredBox(
                        color: SouqColors.bgCanvas.withValues(alpha: 0.92),
                        child: Center(
                          child: Column(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              const CircularProgressIndicator(color: SouqColors.brandPrimary),
                              const SizedBox(height: 14),
                              Text(
                                t.pick(
                                  'Confirming Paymob payment...',
                                  'جارٍ تأكيد عملية الدفع عبر Paymob...',
                                ),
                                style: const TextStyle(
                                  fontWeight: FontWeight.w700,
                                  color: SouqColors.inkPrimary,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _WebPopupPaymobView extends StatelessWidget {
  final SouqAppState state;
  final VoidCallback onOpenPopup;
  final VoidCallback onDone;

  const _WebPopupPaymobView({
    required this.state,
    required this.onOpenPopup,
    required this.onDone,
  });

  @override
  Widget build(BuildContext context) {
    final t = state.t;
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(20),
        child: SouqSectionCard(
          padding: const EdgeInsets.all(22),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const Icon(
                Icons.lock_outline_rounded,
                size: 40,
                color: SouqColors.brandPrimary,
              ),
              const SizedBox(height: 12),
              Text(
                t.pick(
                  'Complete Paymob Checkout',
                  'إتمام الدفع عبر بوابة Paymob',
                ),
                textAlign: TextAlign.center,
                style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
              ),
              const SizedBox(height: 8),
              Text(
                supportsPopupPaymobWindow
                    ? t.pick(
                        'Your secure Paymob window opens like Google Sign-In. Once payment finishes, this sheet confirms and closes automatically.',
                        'تفتح نافذة Paymob الآمنة مثل نافذة تسجيل Google، وبمجرد إتمام الدفع يتأكد الطلب تلقائياً وتُغلق النافذة.',
                      )
                    : t.pick(
                        'Embedded Paymob checkout opens directly inside the Android and iOS mobile app.',
                        'تفتح بوابة Paymob المدمجة مباشرة داخل تطبيق الهاتف على Android وiOS.',
                      ),
                textAlign: TextAlign.center,
                style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 13),
              ),
              const SizedBox(height: 18),
              if (supportsPopupPaymobWindow) ...[
                ElevatedButton.icon(
                  onPressed: onOpenPopup,
                  icon: const Icon(Icons.open_in_new_rounded, size: 18),
                  label: Text(t.pick('Open Paymob Window', 'فتح نافذة الدفع Paymob')),
                ),
                const SizedBox(height: 10),
              ],
              OutlinedButton(
                onPressed: onDone,
                child: Text(t.pick('Check Order Status', 'متابعة حالة الطلب')),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
