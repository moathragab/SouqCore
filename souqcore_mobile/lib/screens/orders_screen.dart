import 'dart:async';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';
import 'package:qr_flutter/qr_flutter.dart';
import '../core/api_client.dart';
import '../core/app_state.dart';
import '../core/models.dart';
import '../core/theme.dart';
import '../widgets/souq_widgets.dart';

class OrdersScreen extends StatefulWidget {
  final SouqAppState state;
  final VoidCallback onRequireAuth;

  const OrdersScreen({
    super.key,
    required this.state,
    required this.onRequireAuth,
  });

  @override
  State<OrdersScreen> createState() => _OrdersScreenState();
}

class _OrdersScreenState extends State<OrdersScreen> {
  List<MasterOrderDto> _orders = const [];
  bool _loading = false;
  String? _error;
  String? _busyId;
  int _lastNonce = 0;

  @override
  void initState() {
    super.initState();
    _lastNonce = widget.state.orderRefreshNonce;
    widget.state.addListener(_onStateChanged);
    if (widget.state.isCustomer) {
      _loadOrders();
    }
  }

  @override
  void dispose() {
    widget.state.removeListener(_onStateChanged);
    super.dispose();
  }

  void _onStateChanged() {
    if (widget.state.orderRefreshNonce != _lastNonce) {
      _lastNonce = widget.state.orderRefreshNonce;
      if (widget.state.isCustomer) {
        unawaited(_loadOrders());
      }
    }
  }

  Future<void> _loadOrders() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final list = await widget.state.api.fetchMyOrders();
      if (!mounted) return;
      setState(() {
        _orders = list;
        _loading = false;
      });
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = widget.state.t.resolveError(e.code, e.message);
        _loading = false;
      });
    }
  }

  Future<void> _completePayment(MasterOrderDto order) async {
    setState(() => _busyId = order.id);
    try {
      await widget.state.api.simulatePayment(masterOrderId: order.id, succeeded: true);
      await widget.state.refreshCart();
      await widget.state.refreshNotifications();
      await _loadOrders();
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.pick('Payment confirmed! Order placed.', 'تم تأكيد الدفع واعتماد الطلب بنجاح.'),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _busyId = null);
    }
  }

  Future<void> _cancelOrder(MasterOrderDto order) async {
    setState(() => _busyId = order.id);
    try {
      await widget.state.api.cancelOrder(order.id);
      await widget.state.refreshCart();
      await widget.state.refreshNotifications();
      await _loadOrders();
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.pick('Order hold cancelled.', 'تم إلغاء حجز الطلب.'),
        tone: SouqToastTone.info,
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _busyId = null);
    }
  }

  Future<void> _refundSubOrder(VendorOrderDto sub) async {
    final t = widget.state.t;
    final needsApproval = sub.status == 'Shipped' || sub.status == 'Delivered';
    String? reason;

    if (needsApproval) {
      final ctrl = TextEditingController();
      final submitted = await showDialog<bool>(
        context: context,
        builder: (ctx) => Directionality(
          textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
          child: AlertDialog(
            title: Text(t.pick('Request Refund Approval', 'طلب موافقة على الاسترداد')),
            content: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  t.pick(
                    'This sub-order has already been shipped/prepared. Submitting this request sends it to the vendor and platform admin for approval.',
                    'تم تجهيز أو شحن هذا الطلب بالفعل. سيُرسل طلبك للتاجر والإدارة للموافقة قبل إتمام الاسترداد.',
                  ),
                  style: const TextStyle(fontSize: 13, color: SouqColors.inkSecondary),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: ctrl,
                  maxLines: 2,
                  decoration: InputDecoration(
                    labelText: t.pick('Reason (optional)', 'سبب الاسترداد (اختياري)'),
                  ),
                ),
              ],
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.of(ctx).pop(false),
                child: Text(t.pick('Cancel', 'إلغاء')),
              ),
              ElevatedButton(
                onPressed: () => Navigator.of(ctx).pop(true),
                child: Text(t.pick('Submit Request', 'إرسال الطلب')),
              ),
            ],
          ),
        ),
      );
      reason = ctrl.text.trim();
      ctrl.dispose();
      if (submitted != true || !mounted) return;
    }

    setState(() => _busyId = sub.id);
    try {
      final updated = await widget.state.api.refundVendorOrder(sub.id, reason: reason);
      await widget.state.refreshNotifications();
      await _loadOrders();
      if (!mounted) return;
      VendorOrderDto? matched;
      for (final v in updated.vendorOrders) {
        if (v.id == sub.id) {
          matched = v;
          break;
        }
      }
      final pending = matched?.refundRequestStatus == 'PendingApproval';
      showSouqToast(
        context,
        pending
            ? t.pick(
                'Refund request submitted for vendor/admin approval.',
                'تم إرسال طلب الاسترداد بانتظار موافقة التاجر أو الإدارة.',
              )
            : t.pick('Refund processed immediately.', 'تم تنفيذ الاسترداد المالي فوراً.'),
        tone: pending ? SouqToastTone.info : SouqToastTone.success,
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _busyId = null);
    }
  }

  Future<void> _reorderOrder(MasterOrderDto order) async {
    final t = widget.state.t;
    setState(() => _busyId = order.id);
    int added = 0;
    try {
      for (final sub in order.vendorOrders) {
        for (final item in sub.items) {
          try {
            await widget.state.addToCart(item.productId, quantity: item.quantity);
            added += item.quantity;
          } catch (_) {}
        }
      }
      if (!mounted) return;
      if (added > 0) {
        showSouqToast(
          context,
          t.pick('Added $added item(s) to your bag.', 'تمت إضافة $added قطعة إلى السلة.'),
        );
        widget.state.switchTab(1);
      } else {
        showSouqToast(
          context,
          t.pick('Items from this order are currently unavailable.', 'منتجات هذا الطلب غير متوفرة حالياً.'),
          tone: SouqToastTone.warning,
        );
      }
    } finally {
      if (mounted) setState(() => _busyId = null);
    }
  }

  void _showOrderQr(MasterOrderDto order) {
    final t = widget.state.t;
    showDialog<void>(
      context: context,
      builder: (_) => Directionality(
        textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
        child: AlertDialog(
          title: Text(order.orderNumber),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              SizedBox(
                width: 190,
                height: 190,
                child: QrImageView(
                  data: 'souqcore://order/${order.orderNumber}/${order.status}',
                  backgroundColor: Colors.white,
                ),
              ),
              const SizedBox(height: 10),
              Text(
                t.pick(
                  'Delivery Pass · ${order.shippingCity}',
                  'بطاقة تسليم الطلب · ${order.shippingCity}',
                ),
                style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 13),
              ),
            ],
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(context).pop(),
              child: Text(t.pick('Close', 'إغلاق')),
            ),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.state,
      builder: (context, _) {
        final t = widget.state.t;

        if (!widget.state.isAuthenticated) {
          return Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: SouqSectionCard(
                padding: const EdgeInsets.all(24),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(Icons.receipt_long_outlined, size: 42, color: SouqColors.brandPrimary),
                    const SizedBox(height: 12),
                    Text(
                      t.pick('Track Your Orders', 'تتبّع طلباتك'),
                      style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
                    ),
                    const SizedBox(height: 6),
                    Text(
                      t.pick(
                        'Sign in as a Customer to follow sub-order fulfillment and instant shipping updates.',
                        'سجّل الدخول بحساب عميل لمتابعة تجهيز الطلبات وتحديثات الشحن الفورية.',
                      ),
                      textAlign: TextAlign.center,
                      style: const TextStyle(color: SouqColors.inkSecondary),
                    ),
                    const SizedBox(height: 14),
                    ElevatedButton(
                      onPressed: widget.onRequireAuth,
                      child: Text(t.pick('Sign In', 'تسجيل الدخول')),
                    ),
                  ],
                ),
              ),
            ),
          );
        }

        if (!widget.state.isCustomer) {
          return Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: SouqSectionCard(
                padding: const EdgeInsets.all(24),
                child: Text(
                  t.pick(
                    'Order history is displayed for Customer accounts. Use your Portal tab to manage incoming orders.',
                    'سجل الطلبات متاح لحسابات العملاء. استخدم بوابة العمل لمتابعة الطلبات الواردة.',
                  ),
                  textAlign: TextAlign.center,
                  style: const TextStyle(color: SouqColors.inkSecondary),
                ),
              ),
            ),
          );
        }

        if (_loading && _orders.isEmpty) {
          return const Center(child: CircularProgressIndicator());
        }

        if (_error != null && _orders.isEmpty) {
          return Center(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(_error!),
                const SizedBox(height: 10),
                ElevatedButton(
                  onPressed: _loadOrders,
                  child: Text(t.pick('Retry', 'إعادة المحاولة')),
                ),
              ],
            ),
          );
        }

        return RefreshIndicator(
          color: SouqColors.brandPrimary,
          onRefresh: _loadOrders,
          child: _orders.isEmpty
              ? ListView(
                  padding: const EdgeInsets.all(24),
                  children: [
                    SouqSectionCard(
                      padding: const EdgeInsets.all(24),
                      child: Column(
                        children: [
                          const Icon(Icons.inventory_2_outlined, size: 40, color: SouqColors.inkMuted),
                          const SizedBox(height: 10),
                          Text(
                            t.pick('No orders placed yet.', 'لم تقم بإجراء أي طلبات بعد.'),
                            style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16),
                          ),
                          const SizedBox(height: 6),
                          ElevatedButton(
                            onPressed: () => widget.state.switchTab(0),
                            child: Text(t.pick('Browse Catalog', 'تصفح المتجر')),
                          ),
                        ],
                      ),
                    ),
                  ],
                )
              : ListView.separated(
                  padding: const EdgeInsets.all(16),
                  itemCount: _orders.length,
                  separatorBuilder: (_, _) => const SizedBox(height: 12),
                  itemBuilder: (_, idx) {
                    final order = _orders[idx];
                    return SouqSectionCard(
                      padding: const EdgeInsets.all(14),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Row(
                            children: [
                              Expanded(
                                child: Text(
                                  order.orderNumber,
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w800,
                                    fontSize: 15,
                                  ),
                                ),
                              ),
                              const SizedBox(width: 6),
                              Flexible(
                                flex: 0,
                                child: SouqBadge.forStatus(
                                  order.status,
                                  t.statusLabel(order.status),
                                ),
                              ),
                              IconButton(
                                visualDensity: VisualDensity.compact,
                                constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                                padding: EdgeInsets.zero,
                                icon: const Icon(Icons.qr_code_2_rounded, size: 20),
                                tooltip: t.pick('Order Pass QR', 'رمز QR للطلب'),
                                onPressed: () => _showOrderQr(order),
                              ),
                            ],
                          ),
                          const SizedBox(height: 4),
                          Text(
                            '${t.formatDate(order.createdAtUtc)} · ${order.shippingCity}',
                            style: const TextStyle(color: SouqColors.inkMuted, fontSize: 12),
                          ),
                          const SizedBox(height: 4),
                          Text(
                            order.shippingAddress,
                            style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12.5),
                          ),
                          const SizedBox(height: 8),
                          Wrap(
                            spacing: 8,
                            runSpacing: 6,
                            crossAxisAlignment: WrapCrossAlignment.center,
                            children: [
                              Text(
                                t.formatUsd(order.totalAmount),
                                style: const TextStyle(
                                  fontWeight: FontWeight.w800,
                                  fontSize: 16,
                                  color: SouqColors.brandPrimary,
                                ),
                              ),
                              if (order.discountAmount > 0)
                                SouqBadge(
                                  label: '${order.couponCode ?? 'PROMO'} -${t.formatUsd(order.discountAmount)}',
                                  tone: SouqBadgeTone.green,
                                ),
                            ],
                          ),
                          if (order.status == 'Reserved') ...[
                            const SizedBox(height: 10),
                            if (order.stripePaymentIntentId?.startsWith('paymob:') ?? false)
                              Padding(
                                padding: const EdgeInsets.only(bottom: 8),
                                child: Text(
                                  t.pick(
                                    'Awaiting Paymob confirmation. Cancel this hold to start a fresh payment from your Bag.',
                                    'بانتظار تأكيد بوابة Paymob. يمكنك إلغاء الحجز لبدء دفع جديد من الحقيبة.',
                                  ),
                                  style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12),
                                ),
                              ),
                            Wrap(
                              spacing: 8,
                              runSpacing: 8,
                              crossAxisAlignment: WrapCrossAlignment.center,
                              children: [
                                if (order.stripePaymentIntentId?.startsWith('paymob:') ?? false)
                                  SouqBadge(
                                    label: t.pick(
                                      'Paymob (EGP) · Awaiting confirmation',
                                      'Paymob (ج.م) · بانتظار تأكيد الدفع',
                                    ),
                                    tone: SouqBadgeTone.warning,
                                  )
                                else if ((order.stripePaymentIntentId?.startsWith('pi_sim_') ?? false) &&
                                    widget.state.config.demoAuthEnabled &&
                                    widget.state.config.enabledPaymentProviders.contains('Simulation'))
                                  ElevatedButton.icon(
                                    onPressed: _busyId == order.id ? null : () => _completePayment(order),
                                    icon: const Icon(Icons.credit_card_rounded, size: 16),
                                    label: Text(t.pick('Pay Now', 'إتمام الدفع')),
                                  ),
                                OutlinedButton(
                                  onPressed: _busyId == order.id ? null : () => _cancelOrder(order),
                                  child: Text(t.pick('Cancel Hold', 'إلغاء الحجز')),
                                ),
                              ],
                            ),
                          ],
                          const Divider(height: 20, color: SouqColors.borderSubtle),
                          ...order.vendorOrders.map(
                            (sub) => Container(
                              margin: const EdgeInsets.only(bottom: 8),
                              padding: const EdgeInsets.all(10),
                              decoration: BoxDecoration(
                                color: SouqColors.bgCanvas,
                                borderRadius: BorderRadius.circular(12),
                                border: Border.all(color: SouqColors.borderSubtle),
                              ),
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Row(
                                    children: [
                                      Expanded(
                                        child: Text(
                                          '${t.pick(sub.vendorNameEn, sub.vendorNameAr)} · ${sub.subOrderNumber}',
                                          maxLines: 2,
                                          overflow: TextOverflow.ellipsis,
                                          style: const TextStyle(
                                            fontWeight: FontWeight.w700,
                                            fontSize: 13,
                                          ),
                                        ),
                                      ),
                                      const SizedBox(width: 8),
                                      Flexible(
                                        flex: 0,
                                        child: SouqBadge.forStatus(
                                          sub.status,
                                          t.statusLabel(sub.status),
                                        ),
                                      ),
                                    ],
                                  ),
                                  if (sub.trackingCode != null && sub.trackingCode!.isNotEmpty) ...[
                                    const SizedBox(height: 6),
                                    InkWell(
                                      borderRadius: BorderRadius.circular(8),
                                      onTap: () async {
                                        final messenger = ScaffoldMessenger.of(context);
                                        await Clipboard.setData(ClipboardData(text: sub.trackingCode!));
                                        if (!mounted) return;
                                        showSouqToastOn(
                                          messenger,
                                          t.pick(
                                            'Copied tracking code ${sub.trackingCode}',
                                            'تم نسخ رمز التتبع ${sub.trackingCode}',
                                          ),
                                          tone: SouqToastTone.info,
                                        );
                                      },
                                      child: Row(
                                        mainAxisSize: MainAxisSize.min,
                                        children: [
                                          const Icon(
                                            Icons.local_shipping_outlined,
                                            size: 14,
                                            color: SouqColors.brandPrimary,
                                          ),
                                          const SizedBox(width: 4),
                                          Flexible(
                                            child: Text(
                                              '${t.pick('Tracking', 'رمز التتبع')}: ${sub.trackingCode}',
                                              maxLines: 1,
                                              overflow: TextOverflow.ellipsis,
                                              style: const TextStyle(
                                                color: SouqColors.brandPrimary,
                                                fontWeight: FontWeight.w700,
                                                fontSize: 12,
                                              ),
                                            ),
                                          ),
                                          const SizedBox(width: 4),
                                          const Icon(
                                            Icons.copy_rounded,
                                            size: 13,
                                            color: SouqColors.brandPrimary,
                                          ),
                                        ],
                                      ),
                                    ),
                                  ],
                                  const SizedBox(height: 8),
                                  _OrderProgressTimeline(
                                    status: sub.status,
                                    isArabic: widget.state.isArabic,
                                  ),
                                  const SizedBox(height: 6),
                                  ...sub.items.map(
                                    (item) => Padding(
                                      padding: const EdgeInsets.only(bottom: 2),
                                      child: Row(
                                        children: [
                                          Expanded(
                                            child: Text(
                                              '${t.pick(item.nameEn, item.nameAr)} × ${item.quantity}',
                                              style: const TextStyle(
                                                fontSize: 12.5,
                                                color: SouqColors.inkSecondary,
                                              ),
                                            ),
                                          ),
                                          Text(
                                            t.formatUsd(item.lineTotal),
                                            style: const TextStyle(
                                              fontSize: 12.5,
                                              fontWeight: FontWeight.w600,
                                            ),
                                          ),
                                        ],
                                      ),
                                    ),
                                  ),
                                  if (sub.refundRequestStatus == 'PendingApproval') ...[
                                    const SizedBox(height: 6),
                                    SouqBadge(
                                      label: t.pick('Refund Pending Approval', 'الاسترداد بانتظار الموافقة'),
                                      tone: SouqBadgeTone.warning,
                                    ),
                                  ] else if (sub.refundRequestStatus == 'Rejected') ...[
                                    const SizedBox(height: 6),
                                    SouqBadge(
                                      label: t.pick('Refund Declined', 'تم رفض طلب الاسترداد'),
                                      tone: SouqBadgeTone.danger,
                                    ),
                                  ],
                                  if ((sub.refundReason != null && sub.refundReason!.isNotEmpty) ||
                                      (sub.refundReviewNote != null && sub.refundReviewNote!.isNotEmpty)) ...[
                                    const SizedBox(height: 4),
                                    Text(
                                      [
                                        if (sub.refundReason != null && sub.refundReason!.isNotEmpty)
                                          '${t.pick('Reason', 'السبب')}: ${sub.refundReason}',
                                        if (sub.refundReviewNote != null && sub.refundReviewNote!.isNotEmpty)
                                          '${t.pick('Note', 'ملاحظة')}: ${sub.refundReviewNote}',
                                      ].join(' · '),
                                      style: const TextStyle(fontSize: 12, color: SouqColors.inkMuted),
                                    ),
                                  ],
                                  if ((sub.status == 'Paid' ||
                                          sub.status == 'Processing' ||
                                          sub.status == 'Shipped' ||
                                          sub.status == 'Delivered') &&
                                      sub.refundRequestStatus != 'PendingApproval') ...[
                                    const SizedBox(height: 6),
                                    Align(
                                      alignment: AlignmentDirectional.centerEnd,
                                      child: TextButton(
                                        onPressed: _busyId == sub.id ? null : () => _refundSubOrder(sub),
                                        child: Text(
                                          (sub.status == 'Shipped' || sub.status == 'Delivered')
                                              ? t.pick('Request Refund (Approval)', 'طلب استرداد بموافقة')
                                              : t.pick('Instant Refund', 'استرداد فوري'),
                                          style: const TextStyle(color: SouqColors.statusDanger),
                                        ),
                                      ),
                                    ),
                                  ],
                                ],
                              ),
                            ),
                          ),
                          if (order.vendorOrders.isNotEmpty)
                            Align(
                              alignment: AlignmentDirectional.centerEnd,
                              child: OutlinedButton.icon(
                                onPressed: _busyId == order.id ? null : () => _reorderOrder(order),
                                icon: const Icon(Icons.replay_rounded, size: 17),
                                label: Text(t.pick('Reorder Items', 'إعادة طلب المنتجات')),
                              ),
                            ),
                        ],
                      ),
                    );
                  },
                ),
        );
      },
    );
  }
}

class _OrderProgressTimeline extends StatelessWidget {
  final String status;
  final bool isArabic;

  const _OrderProgressTimeline({
    required this.status,
    required this.isArabic,
  });

  @override
  Widget build(BuildContext context) {
    if (status == 'Cancelled' || status == 'Refunded' || status == 'Reserved') {
      return const SizedBox.shrink();
    }

    final stepIndex = switch (status) {
      'Paid' => 0,
      'Processing' => 1,
      'Shipped' => 2,
      'Delivered' || 'Completed' => 3,
      _ => 0,
    };

    final labels = isArabic
        ? const ['مدفوع', 'تجهيز', 'شحن', 'وصل']
        : const ['Paid', 'Packed', 'Shipped', 'Delivered'];

    return Row(
      children: List.generate(labels.length, (idx) {
        final done = idx <= stepIndex;
        return Expanded(
          child: Column(
            children: [
              Row(
                children: [
                  Expanded(
                    child: Container(
                      height: 2,
                      color: idx == 0
                          ? Colors.transparent
                          : (done ? SouqColors.brandPrimary : SouqColors.borderSubtle),
                    ),
                  ),
                  Container(
                    width: 14,
                    height: 14,
                    decoration: BoxDecoration(
                      color: done ? SouqColors.brandPrimary : SouqColors.bgSurface,
                      shape: BoxShape.circle,
                      border: Border.all(
                        color: done ? SouqColors.brandPrimary : SouqColors.borderStrong,
                        width: 1.5,
                      ),
                    ),
                    child: done
                        ? const Icon(Icons.check, size: 9, color: Colors.white)
                        : null,
                  ),
                  Expanded(
                    child: Container(
                      height: 2,
                      color: idx == labels.length - 1
                          ? Colors.transparent
                          : (idx < stepIndex ? SouqColors.brandPrimary : SouqColors.borderSubtle),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 3),
              Text(
                labels[idx],
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 10,
                  fontWeight: done ? FontWeight.w700 : FontWeight.w500,
                  color: done ? SouqColors.brandPrimary : SouqColors.inkMuted,
                ),
              ),
            ],
          ),
        );
      }),
    );
  }
}
