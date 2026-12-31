import 'dart:async';
import 'dart:math';
import 'package:flutter/foundation.dart';
import 'package:material_ui/material_ui.dart';
import 'package:qr_flutter/qr_flutter.dart';
import '../core/api_client.dart';
import '../core/app_state.dart';
import '../core/models.dart';
import '../core/paymob_webview.dart';
import '../core/theme.dart';
import '../widgets/souq_widgets.dart';
import 'paymob_checkout_screen.dart';

class CartCheckoutScreen extends StatefulWidget {
  final SouqAppState state;
  final VoidCallback onRequireAuth;
  final VoidCallback onOrderCompleted;

  const CartCheckoutScreen({
    super.key,
    required this.state,
    required this.onRequireAuth,
    required this.onOrderCompleted,
  });

  @override
  State<CartCheckoutScreen> createState() => _CartCheckoutScreenState();
}

class _CartCheckoutScreenState extends State<CartCheckoutScreen> {
  final _cityCtrl = TextEditingController();
  final _addressCtrl = TextEditingController();
  final _couponCtrl = TextEditingController();

  List<CustomerAddress> _savedAddresses = const [];
  String _selectedAddressId = 'custom';
  CouponPreview? _appliedCoupon;
  String _selectedProvider = '';
  String? _busyProductId;
  bool _checkingOut = false;
  bool _applyingCoupon = false;

  @override
  void initState() {
    super.initState();
    widget.state.refreshPublicConfig();
    _loadAddresses();
  }

  List<String> _supportedProviders() {
    final cfg = widget.state.config;
    final out = <String>[];
    if (cfg.paymobEnabled && cfg.enabledPaymentProviders.contains('Paymob')) {
      out.add('Paymob');
    }
    if (cfg.enabledPaymentProviders.contains('Simulation')) {
      out.add('Simulation');
    }
    return out;
  }

  @override
  void dispose() {
    _cityCtrl.dispose();
    _addressCtrl.dispose();
    _couponCtrl.dispose();
    super.dispose();
  }

  Future<void> _loadAddresses() async {
    if (!widget.state.isCustomer) return;
    try {
      final settings = await widget.state.api.fetchAccountSettings();
      if (!mounted) return;
      final list = settings.addresses;
      if (list.isNotEmpty) {
        final preferred = list.firstWhere((a) => a.isDefault, orElse: () => list.first);
        setState(() {
          _savedAddresses = list;
          _selectedAddressId = preferred.id;
        });
        _cityCtrl.text = preferred.city;
        _addressCtrl.text = preferred.streetAddress;
      } else {
        setState(() {
          _savedAddresses = list;
          _selectedAddressId = 'custom';
        });
      }
    } catch (_) {}
  }

  Future<void> _applyCoupon() async {
    final code = _couponCtrl.text.trim();
    if (code.isEmpty || widget.state.cart.totalAmount <= 0) return;
    setState(() => _applyingCoupon = true);
    try {
      final preview = await widget.state.api.validateCoupon(
        code: code,
        subtotalUsd: widget.state.cart.totalAmount,
      );
      if (!mounted) return;
      setState(() {
        _appliedCoupon = preview;
        _applyingCoupon = false;
      });
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _appliedCoupon = null;
        _applyingCoupon = false;
      });
      showSouqToast(
        context,
        widget.state.t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    }
  }

  Future<void> _updateQty(String productId, int qty) async {
    setState(() => _busyProductId = productId);
    try {
      await widget.state.updateCartQuantity(productId, qty);
      if (_appliedCoupon != null) {
        setState(() => _appliedCoupon = null);
      }
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _busyProductId = null);
    }
  }

  String _newIdempotencyKey() {
    final rng = Random.secure();
    final n = rng.nextInt(999999);
    return 'mob-${DateTime.now().microsecondsSinceEpoch}-$n';
  }

  Future<void> _checkout() async {
    final t = widget.state.t;
    if (_cityCtrl.text.trim().isEmpty || _addressCtrl.text.trim().isEmpty) {
      showSouqToast(
        context,
        t.pick('Please enter shipping city and address.', 'أدخل مدينة وعنوان الشحن.'),
        tone: SouqToastTone.warning,
      );
      return;
    }

    final providers = _supportedProviders();
    if (providers.isEmpty) {
      showSouqToast(
        context,
        t.pick('All payment gateways are temporarily paused.', 'جميع بوابات الدفع متوقفة مؤقتاً.'),
        tone: SouqToastTone.warning,
      );
      return;
    }
    final activeProvider = providers.contains(_selectedProvider) ? _selectedProvider : providers.first;
    final promoAllowed = widget.state.config.promoCodesEnabled;

    setState(() => _checkingOut = true);
    try {
      final returnUrl = activeProvider == 'Paymob'
          ? (supportsEmbeddedPaymobWebView
              ? paymobMobileReturnUrl
              : (kIsWeb ? '${Uri.base.origin}/?paymob_return=1' : paymobMobileReturnUrl))
          : null;
      final res = await widget.state.api.checkout(
        shippingCity: _cityCtrl.text.trim(),
        shippingAddress: _addressCtrl.text.trim(),
        idempotencyKey: _newIdempotencyKey(),
        paymentProvider: activeProvider,
        returnUrl: returnUrl,
        couponCode: promoAllowed ? _appliedCoupon?.code : null,
      );
      await widget.state.refreshCart();
      if (!mounted) return;
      setState(() {
        _appliedCoupon = null;
        _couponCtrl.clear();
        _checkingOut = false;
      });

      final bool? paid;
      if (res.paymentProvider == 'Paymob' && (res.checkoutUrl?.isNotEmpty ?? false)) {
        paid = await PaymobCheckoutScreen.show(
          context,
          state: widget.state,
          checkout: res,
        );
      } else {
        paid = await _PaymentSheet.show(
          context: context,
          state: widget.state,
          checkout: res,
        );
      }
      if (!mounted) return;
      if (paid == true) {
        widget.onOrderCompleted();
      }
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _checkingOut = false);
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.state,
      builder: (context, _) {
        final t = widget.state.t;

        if (!widget.state.isAuthenticated) {
          return _GateCard(
            icon: Icons.shopping_bag_outlined,
            title: t.pick('Your Shopping Bag', 'حقيبة التسوق'),
            subtitle: t.pick(
              'Sign in as a Customer to manage multi-vendor items and reserve stock.',
              'سجّل الدخول بحساب عميل لإدارة الحقيبة وحجز المخزون.',
            ),
            actionLabel: t.pick('Sign In / Demo Customer', 'تسجيل الدخول'),
            onAction: widget.onRequireAuth,
          );
        }

        if (!widget.state.isCustomer) {
          return _GateCard(
            icon: Icons.store_mall_directory_outlined,
            title: t.pick('Customer Bag Only', 'حقيبة العملاء فقط'),
            subtitle: t.pick(
              'You are currently signed in as ${t.roleLabel(widget.state.user!.role)}. Switch to a Customer account to place orders.',
              'أنت مسجل حالياً بصلاحية ${t.roleLabel(widget.state.user!.role)}. انتقل لحساب عميل لإجراء طلب.',
            ),
            actionLabel: t.pick('Back to Storefront', 'العودة للمتجر'),
            onAction: () => widget.state.switchTab(0),
          );
        }

        final cart = widget.state.cart;
        if (cart.vendorGroups.isEmpty) {
          return _GateCard(
            icon: Icons.shopping_bag_outlined,
            title: t.pick('Your Bag is Empty', 'حقيبة التسوق فارغة'),
            subtitle: t.pick(
              'Browse curated workshops to add architectural tools to your bag.',
              'تصفح المتاجر المعتمدة وأضف منتجات التصميم إلى حقيبتك.',
            ),
            actionLabel: t.pick('Explore Catalog', 'تصفح المنتجات'),
            onAction: () => widget.state.switchTab(0),
          );
        }

        final providers = _supportedProviders();
        final activeProvider = providers.contains(_selectedProvider)
            ? _selectedProvider
            : (providers.isNotEmpty ? providers.first : '');
        final activeCoupon = widget.state.config.promoCodesEnabled ? _appliedCoupon : null;
        final finalTotal = activeCoupon?.finalTotalUsd ?? cart.totalAmount;

        return ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.center,
              children: [
                Expanded(
                  child: Wrap(
                    spacing: 8,
                    runSpacing: 4,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: [
                      Text(
                        t.pick('Multi-Vendor Bag', 'حقيبة متعددة التجار'),
                        style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
                      ),
                      SouqBadge(label: '${cart.totalItemCount}', tone: SouqBadgeTone.green),
                    ],
                  ),
                ),
                const SizedBox(width: 8),
                TextButton(
                  style: TextButton.styleFrom(
                    padding: const EdgeInsets.symmetric(horizontal: 8),
                    tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                  ),
                  onPressed: widget.state.clearCart,
                  child: Text(
                    t.pick('Clear all', 'إفراغ الكل'),
                    style: const TextStyle(color: SouqColors.statusDanger),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 10),
            _ShippingProgressBanner(
              subtotalUsd: cart.totalAmount,
              isArabic: widget.state.isArabic,
            ),
            const SizedBox(height: 12),
            ...cart.vendorGroups.map(
              (group) => Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: SouqSectionCard(
                  padding: const EdgeInsets.all(14),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          Expanded(
                            child: Align(
                              alignment: AlignmentDirectional.centerStart,
                              child: SouqBadge(
                                label: t.pick(group.vendorNameEn, group.vendorNameAr),
                                tone: SouqBadgeTone.green,
                              ),
                            ),
                          ),
                          const SizedBox(width: 8),
                          Text(
                            t.formatUsd(group.subtotal),
                            style: const TextStyle(
                              fontWeight: FontWeight.w800,
                              color: SouqColors.brandPrimary,
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 10),
                      ...group.items.map(
                        (item) => Padding(
                          padding: const EdgeInsets.only(bottom: 10),
                          child: Row(
                            children: [
                              SouqCachedImage(
                                resolvedUrl: widget.state.api.resolveImageUrl(item.imageUrl),
                                cacheWidth: 220,
                                width: 58,
                                height: 58,
                                borderRadius: BorderRadius.circular(10),
                                fallbackLabel: item.sku,
                              ),
                              const SizedBox(width: 10),
                              Expanded(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      t.pick(item.nameEn, item.nameAr),
                                      maxLines: 2,
                                      overflow: TextOverflow.ellipsis,
                                      style: const TextStyle(fontWeight: FontWeight.w700),
                                    ),
                                    Text(
                                      '${t.formatUsd(item.unitPrice)} × ${item.quantity}',
                                      style: const TextStyle(
                                        color: SouqColors.inkSecondary,
                                        fontSize: 12,
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                              Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  IconButton(
                                    visualDensity: VisualDensity.compact,
                                    constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                                    padding: EdgeInsets.zero,
                                    onPressed: _busyProductId == item.productId
                                        ? null
                                        : () => _updateQty(item.productId, item.quantity - 1),
                                    icon: Icon(
                                      item.quantity <= 1
                                          ? Icons.delete_outline_rounded
                                          : Icons.remove_circle_outline_rounded,
                                      size: 20,
                                      color: item.quantity <= 1
                                          ? SouqColors.statusDanger
                                          : SouqColors.inkPrimary,
                                    ),
                                  ),
                                  SizedBox(
                                    width: 24,
                                    child: Text(
                                      '${item.quantity}',
                                      textAlign: TextAlign.center,
                                      style: const TextStyle(fontWeight: FontWeight.w700),
                                    ),
                                  ),
                                  IconButton(
                                    visualDensity: VisualDensity.compact,
                                    constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                                    padding: EdgeInsets.zero,
                                    onPressed: (_busyProductId == item.productId ||
                                            item.quantity >= item.availableStock)
                                        ? null
                                        : () => _updateQty(item.productId, item.quantity + 1),
                                    icon: const Icon(Icons.add_circle_outline_rounded, size: 20),
                                  ),
                                ],
                              ),
                            ],
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
            if (widget.state.config.promoCodesEnabled) ...[
              SouqSectionCard(
                padding: const EdgeInsets.all(14),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      t.pick('Promo Code', 'كود الخصم'),
                      style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 14),
                    ),
                    const SizedBox(height: 8),
                    Row(
                      children: [
                        Expanded(
                          child: TextField(
                            controller: _couponCtrl,
                            decoration: InputDecoration(
                              hintText: t.pick('e.g. WELCOME10', 'مثال: WELCOME10'),
                            ),
                          ),
                        ),
                        const SizedBox(width: 8),
                        ElevatedButton(
                          onPressed: _applyingCoupon ? null : _applyCoupon,
                          child: Text(t.pick('Apply', 'تطبيق')),
                        ),
                      ],
                    ),
                    if (_appliedCoupon != null) ...[
                      const SizedBox(height: 8),
                      Chip(
                        label: Text(
                          '${_appliedCoupon!.code}: -${t.formatUsd(_appliedCoupon!.discountAmountUsd)}',
                        ),
                        onDeleted: () => setState(() => _appliedCoupon = null),
                      ),
                    ] else ...[
                      const SizedBox(height: 8),
                      ActionChip(
                        avatar: const Icon(Icons.local_offer_outlined, size: 15),
                        label: Text(
                          t.pick('Use WELCOME10 (-10%)', 'كود WELCOME10 (-10%)'),
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                        ),
                        onPressed: _applyingCoupon
                            ? null
                            : () {
                                _couponCtrl.text = 'WELCOME10';
                                _applyCoupon();
                              },
                      ),
                    ],
                  ],
                ),
              ),
              const SizedBox(height: 12),
            ],
            SouqSectionCard(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    t.pick('Shipping & Payment', 'الشحن وبوابة الدفع'),
                    style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 14),
                  ),
                  if (_savedAddresses.isNotEmpty) ...[
                    const SizedBox(height: 8),
                    DropdownButtonFormField<String>(
                      initialValue: _savedAddresses.any((a) => a.id == _selectedAddressId)
                          ? _selectedAddressId
                          : 'custom',
                      isExpanded: true,
                      decoration: InputDecoration(
                        labelText: t.pick('Saved Address', 'عنوان محفوظ'),
                      ),
                      items: [
                        ..._savedAddresses.map(
                          (a) => DropdownMenuItem(
                            value: a.id,
                            child: Text(
                              '${a.label} — ${a.city}',
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                            ),
                          ),
                        ),
                        DropdownMenuItem(
                          value: 'custom',
                          child: Text(
                            t.pick('Custom shipping address', 'إدخال عنوان جديد يدوياً'),
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                      ],
                      onChanged: (id) {
                        if (id == null) return;
                        setState(() => _selectedAddressId = id);
                        if (id == 'custom') {
                          _cityCtrl.clear();
                          _addressCtrl.clear();
                          return;
                        }
                        final found = _savedAddresses.where((a) => a.id == id).firstOrNull;
                        if (found != null) {
                          _cityCtrl.text = found.city;
                          _addressCtrl.text = found.streetAddress;
                        }
                      },
                    ),
                  ],
                  const SizedBox(height: 10),
                  TextField(
                    controller: _cityCtrl,
                    decoration: InputDecoration(
                      labelText: t.pick('Shipping City', 'المدينة'),
                      hintText: t.pick('e.g. Cairo', 'مثال: القاهرة'),
                    ),
                  ),
                  const SizedBox(height: 10),
                  TextField(
                    controller: _addressCtrl,
                    decoration: InputDecoration(
                      labelText: t.pick('Street Address', 'العنوان التفصيلي'),
                      hintText: t.pick('Street, building, apartment', 'الشارع، المبنى، الشقة'),
                    ),
                  ),
                  const SizedBox(height: 12),
                  if (providers.isEmpty)
                    Container(
                      padding: const EdgeInsets.all(12),
                      decoration: BoxDecoration(
                        color: SouqColors.statusWarning.withValues(alpha: 0.12),
                        borderRadius: BorderRadius.circular(12),
                      ),
                      child: Text(
                        t.pick(
                          'All payment gateways are temporarily paused by administration.',
                          'جميع بوابات الدفع متوقفة مؤقتاً من إدارة النظام.',
                        ),
                        style: const TextStyle(color: SouqColors.statusWarning, fontSize: 12.5, fontWeight: FontWeight.w600),
                      ),
                    )
                  else
                    Wrap(
                      spacing: 8,
                      runSpacing: 6,
                      children: providers.map((provider) {
                        final label = provider == 'Simulation'
                            ? t.pick('Demo Card', 'بطاقة تجريبية')
                            : provider == 'Paymob'
                                ? t.pick('Paymob (In-App)', 'Paymob (داخل التطبيق)')
                                : provider;
                        return ChoiceChip(
                          label: Text(label),
                          selected: activeProvider == provider,
                          onSelected: (_) => setState(() => _selectedProvider = provider),
                        );
                      }).toList(),
                    ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            SouqSectionCard(
              color: SouqColors.bgSurface,
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  _TotalRow(
                    label: t.pick('Subtotal', 'المجموع الفرعي'),
                    value: t.formatUsd(cart.totalAmount),
                  ),
                  if (activeCoupon != null)
                    _TotalRow(
                      label: t.pick('Discount', 'الخصم'),
                      value: '-${t.formatUsd(activeCoupon.discountAmountUsd)}',
                      valueColor: SouqColors.statusSuccess,
                    ),
                  const Divider(height: 18, color: SouqColors.borderSubtle),
                  _TotalRow(
                    label: t.pick('Total Due', 'الإجمالي المستحق'),
                    value: t.formatUsd(finalTotal),
                    bold: true,
                  ),
                  if (widget.state.config.paymobEnabled)
                    Padding(
                      padding: const EdgeInsets.only(top: 4),
                      child: Align(
                        alignment: AlignmentDirectional.centerEnd,
                        child: Text(
                          '≈ ${t.formatEgp(finalTotal, widget.state.config.usdToEgpRate)}',
                          style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12),
                        ),
                      ),
                    ),
                  const SizedBox(height: 14),
                  ElevatedButton.icon(
                    onPressed: (_checkingOut || widget.state.config.maintenanceModeEnabled || providers.isEmpty)
                        ? null
                        : _checkout,
                    icon: _checkingOut
                        ? const SizedBox(
                            width: 16,
                            height: 16,
                            child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white),
                          )
                        : const Icon(Icons.lock_outline_rounded, size: 18),
                    label: Text(
                      widget.state.config.maintenanceModeEnabled
                          ? t.pick('Checkout Paused', 'الدفع متوقف للصيانة')
                          : t.pick('Place Order & Pay', 'تأكيد الطلب والدفع'),
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 24),
          ],
        );
      },
    );
  }
}

class _TotalRow extends StatelessWidget {
  final String label;
  final String value;
  final bool bold;
  final Color? valueColor;

  const _TotalRow({
    required this.label,
    required this.value,
    this.bold = false,
    this.valueColor,
  });

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 2),
      child: Row(
        children: [
          Expanded(
            child: Text(
              label,
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontWeight: bold ? FontWeight.w800 : FontWeight.w500,
                fontSize: bold ? 15.5 : 13.5,
                color: SouqColors.inkPrimary,
              ),
            ),
          ),
          const SizedBox(width: 8),
          Text(
            value,
            style: TextStyle(
              fontWeight: bold ? FontWeight.w800 : FontWeight.w700,
              fontSize: bold ? 18 : 14,
              color: valueColor ?? SouqColors.inkPrimary,
            ),
          ),
        ],
      ),
    );
  }
}

class _GateCard extends StatelessWidget {
  final IconData icon;
  final String title;
  final String subtitle;
  final String actionLabel;
  final VoidCallback onAction;

  const _GateCard({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.actionLabel,
    required this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: SouqSectionCard(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(icon, size: 42, color: SouqColors.brandPrimary),
              const SizedBox(height: 12),
              Text(
                title,
                textAlign: TextAlign.center,
                style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
              ),
              const SizedBox(height: 6),
              Text(
                subtitle,
                textAlign: TextAlign.center,
                style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 13.5),
              ),
              const SizedBox(height: 16),
              ElevatedButton(onPressed: onAction, child: Text(actionLabel)),
            ],
          ),
        ),
      ),
    );
  }
}

class _ShippingProgressBanner extends StatelessWidget {
  final double subtotalUsd;
  final bool isArabic;

  const _ShippingProgressBanner({
    required this.subtotalUsd,
    required this.isArabic,
  });

  @override
  Widget build(BuildContext context) {
    const threshold = 150.0;
    final progress = (subtotalUsd / threshold).clamp(0.0, 1.0);
    final unlocked = subtotalUsd >= threshold;
    final remaining = (threshold - subtotalUsd).clamp(0.0, threshold);
    final text = unlocked
        ? (isArabic
            ? 'تم فتح الشحن السريع المجاني لطلبات فوق \$150!'
            : 'Unlocked complimentary express shipping (\$150+)')
        : (isArabic
            ? 'أضف \$${remaining.toStringAsFixed(2)} للشحن السريع المجاني'
            : 'Add \$${remaining.toStringAsFixed(2)} more for free express shipping');

    return SouqSectionCard(
      color: unlocked ? SouqColors.brandPrimarySoft : SouqColors.bgSurface,
      padding: const EdgeInsets.all(12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(
                unlocked ? Icons.local_shipping_rounded : Icons.local_shipping_outlined,
                size: 18,
                color: SouqColors.brandPrimary,
              ),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  text,
                  style: const TextStyle(
                    fontSize: 12.5,
                    fontWeight: FontWeight.w700,
                    color: SouqColors.inkPrimary,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          ClipRRect(
            borderRadius: BorderRadius.circular(999),
            child: LinearProgressIndicator(
              value: progress,
              minHeight: 6,
              backgroundColor: SouqColors.borderSubtle,
              color: SouqColors.brandPrimary,
            ),
          ),
        ],
      ),
    );
  }
}

class _PaymentSheet extends StatefulWidget {
  final SouqAppState state;
  final CheckoutResponse checkout;

  const _PaymentSheet({required this.state, required this.checkout});

  static Future<bool?> show({
    required BuildContext context,
    required SouqAppState state,
    required CheckoutResponse checkout,
  }) {
    return showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      isDismissible: false,
      backgroundColor: SouqColors.bgCanvas,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(22)),
      ),
      builder: (_) => _PaymentSheet(state: state, checkout: checkout),
    );
  }

  @override
  State<_PaymentSheet> createState() => _PaymentSheetState();
}

class _PaymentSheetState extends State<_PaymentSheet> {
  final _holderCtrl = TextEditingController(text: 'Nadia Mansour');
  final _cardCtrl = TextEditingController();
  final _expiryCtrl = TextEditingController();
  final _cvvCtrl = TextEditingController();

  late Timer _countdownTimer;
  int _secondsRemaining = 900;
  bool _submitting = false;
  bool _showQr = false;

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
  }

  @override
  void dispose() {
    _countdownTimer.cancel();
    _holderCtrl.dispose();
    _cardCtrl.dispose();
    _expiryCtrl.dispose();
    _cvvCtrl.dispose();
    super.dispose();
  }

  String _formatClock(int totalSec) {
    final m = (totalSec ~/ 60).toString().padLeft(2, '0');
    final s = (totalSec % 60).toString().padLeft(2, '0');
    return '$m:$s';
  }

  void _fillDemoCard() {
    setState(() {
      _holderCtrl.text = 'Nadia Mansour';
      _cardCtrl.text = '4242 4242 4242 4242';
      _expiryCtrl.text = '12/29';
      _cvvCtrl.text = '424';
    });
  }

  Future<void> _submitSimulation(bool succeeded) async {
    final t = widget.state.t;
    setState(() => _submitting = true);
    try {
      await widget.state.api.simulatePayment(
        masterOrderId: widget.checkout.order.id,
        succeeded: succeeded,
      );
      await widget.state.refreshCart();
      await widget.state.refreshNotifications();
      widget.state.bumpOrderRefresh();
      if (!mounted) return;
      showSouqToast(
        context,
        succeeded
            ? t.pick('Payment authorized! Order confirmed.', 'تم اعتماد الدفع وتأكيد الطلب!')
            : t.pick('Payment declined and stock released.', 'تم رفض الدفع وتحرير المخزون.'),
        tone: succeeded ? SouqToastTone.success : SouqToastTone.warning,
      );
      Navigator.of(context).pop(succeeded);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _submitting = false);
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    }
  }

  Future<void> _cancelAndClose() async {
    if (_submitting) return;
    setState(() => _submitting = true);
    try {
      await widget.state.api.cancelOrder(widget.checkout.order.id);
    } catch (_) {}
    await widget.state.refreshCart();
    widget.state.bumpOrderRefresh();
    if (!mounted) return;
    Navigator.of(context).pop(false);
  }

  @override
  Widget build(BuildContext context) {
    final t = widget.state.t;
    final order = widget.checkout.order;
    final isPaymob = widget.checkout.paymentProvider == 'Paymob' &&
        (widget.checkout.checkoutUrl?.isNotEmpty ?? false);

    return Directionality(
      textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
      child: Padding(
        padding: EdgeInsets.fromLTRB(
          16,
          14,
          16,
          MediaQuery.of(context).viewInsets.bottom + 20,
        ),
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Wrap(
                      spacing: 6,
                      runSpacing: 6,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        SouqBadge(label: order.orderNumber, tone: SouqBadgeTone.green),
                        SouqBadge(
                          label: '${t.pick('Hold', 'حجز')} ${_formatClock(_secondsRemaining)}',
                          tone: SouqBadgeTone.terracotta,
                        ),
                      ],
                    ),
                  ),
                  IconButton(
                    icon: Icon(_showQr ? Icons.credit_card_rounded : Icons.qr_code_2_rounded),
                    tooltip: t.pick('Toggle QR Pass', 'عرض رمز QR'),
                    onPressed: () => setState(() => _showQr = !_showQr),
                  ),
                  IconButton(
                    icon: const Icon(Icons.close_rounded),
                    onPressed: _submitting ? null : _cancelAndClose,
                  ),
                ],
              ),
              const SizedBox(height: 8),
              Text(
                '${t.formatUsd(order.totalAmount)}  ·  ${t.formatEgp(order.totalAmount, widget.state.config.usdToEgpRate)}',
                style: const TextStyle(
                  fontSize: 20,
                  fontWeight: FontWeight.w800,
                  color: SouqColors.brandPrimary,
                ),
              ),
              const SizedBox(height: 12),
              if (_showQr || isPaymob) ...[
                SouqSectionCard(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    children: [
                      QrImageView(
                        data: widget.checkout.checkoutUrl ?? 'souqcore://order/${order.orderNumber}',
                        size: 164,
                        backgroundColor: Colors.white,
                      ),
                      const SizedBox(height: 10),
                      Text(
                        isPaymob
                            ? t.pick(
                                'Scan to open Paymob checkout or authorize in demo mode below.',
                                'امسح الرمز لفتح بوابة Paymob أو اعتمد الدفع التجريبي أدناه.',
                              )
                            : t.pick(
                                'SouqCore Mobile Pass QR for ${order.orderNumber}',
                                'رمز QR المرجعي للطلب ${order.orderNumber}',
                              ),
                        textAlign: TextAlign.center,
                        style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12.5),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
              ],
              if (!isPaymob) ...[
                Wrap(
                  alignment: WrapAlignment.spaceBetween,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  spacing: 8,
                  runSpacing: 4,
                  children: [
                    Text(
                      t.pick('Card Details', 'بيانات البطاقة'),
                      style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 15),
                    ),
                    TextButton.icon(
                      onPressed: _fillDemoCard,
                      icon: const Icon(Icons.auto_fix_high_rounded, size: 16),
                      label: Text(t.pick('Fill Demo 4242', 'تعبئة 4242')),
                    ),
                  ],
                ),
                TextField(
                  controller: _holderCtrl,
                  decoration: InputDecoration(
                    labelText: t.pick('Cardholder Name', 'اسم حامل البطاقة'),
                  ),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: _cardCtrl,
                  keyboardType: TextInputType.number,
                  decoration: InputDecoration(
                    labelText: t.pick('Card Number', 'رقم البطاقة'),
                    hintText: '4242 4242 4242 4242',
                  ),
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: _expiryCtrl,
                        decoration: InputDecoration(
                          labelText: t.pick('MM/YY', 'الشهر/السنة'),
                          hintText: '12/29',
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: _cvvCtrl,
                        keyboardType: TextInputType.number,
                        decoration: const InputDecoration(labelText: 'CVV', hintText: '424'),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 14),
                ElevatedButton.icon(
                  onPressed: _submitting ? null : () => _submitSimulation(true),
                  icon: const Icon(Icons.verified_user_outlined, size: 18),
                  label: Text(t.pick('Authorize & Pay', 'اعتماد الدفع الآن')),
                ),
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: _submitting ? null : () => _submitSimulation(false),
                  child: Text(
                    t.pick('Simulate Decline (Release Stock)', 'محاكاة الرفض (تحرير المخزون)'),
                  ),
                ),
              ] else ...[
                ElevatedButton(
                  onPressed: () => Navigator.of(context).pop(true),
                  child: Text(t.pick('View Order Status', 'متابعة حالة الطلب')),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
