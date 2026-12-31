import 'dart:async';
import 'package:material_ui/material_ui.dart';
import '../core/api_client.dart';
import '../core/app_state.dart';
import '../core/models.dart';
import '../core/theme.dart';
import '../widgets/souq_widgets.dart';

class ProductDetailScreen extends StatefulWidget {
  final SouqAppState state;
  final String productId;
  final VoidCallback onRequireAuth;

  const ProductDetailScreen({
    super.key,
    required this.state,
    required this.productId,
    required this.onRequireAuth,
  });

  @override
  State<ProductDetailScreen> createState() => _ProductDetailScreenState();
}

class _ProductDetailScreenState extends State<ProductDetailScreen> {
  ProductDetail? _detail;
  ProductReviewsSummary _reviews = const ProductReviewsSummary(
    averageRating: 0,
    reviewCount: 0,
    reviews: [],
  );

  bool _loading = true;
  String? _error;
  int _qty = 1;
  bool _adding = false;

  int _rating = 5;
  final _titleCtrl = TextEditingController();
  final _commentCtrl = TextEditingController();
  bool _submittingReview = false;
  int _lastCatalogNonce = 0;
  int _lastReviewNonce = 0;

  @override
  void initState() {
    super.initState();
    _lastCatalogNonce = widget.state.catalogRefreshNonce;
    _lastReviewNonce = widget.state.reviewRefreshNonce;
    widget.state.addListener(_onStateChanged);
    _load();
  }

  @override
  void dispose() {
    widget.state.removeListener(_onStateChanged);
    _titleCtrl.dispose();
    _commentCtrl.dispose();
    super.dispose();
  }

  void _onStateChanged() {
    final catNonce = widget.state.catalogRefreshNonce;
    final revNonce = widget.state.reviewRefreshNonce;
    if (catNonce != _lastCatalogNonce || revNonce != _lastReviewNonce) {
      _lastCatalogNonce = catNonce;
      _lastReviewNonce = revNonce;
      unawaited(_reloadLive());
    } else if (mounted) {
      setState(() {});
    }
  }

  Future<void> _reloadLive() async {
    try {
      final results = await Future.wait([
        widget.state.api.fetchProductDetail(widget.productId),
        widget.state.api.fetchReviews(widget.productId),
      ]);
      if (!mounted) return;
      setState(() {
        _detail = results[0] as ProductDetail;
        _reviews = results[1] as ProductReviewsSummary;
      });
    } catch (_) {}
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final results = await Future.wait([
        widget.state.api.fetchProductDetail(widget.productId),
        widget.state.api.fetchReviews(widget.productId),
      ]);
      if (!mounted) return;
      setState(() {
        _detail = results[0] as ProductDetail;
        _reviews = results[1] as ProductReviewsSummary;
        _loading = false;
      });
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = widget.state.t.resolveError(e.code, e.message);
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _error = '$e';
        _loading = false;
      });
    }
  }

  Future<void> _addToBag() async {
    final detail = _detail;
    if (detail == null) return;
    final t = widget.state.t;
    if (!widget.state.isAuthenticated) {
      Navigator.of(context).pop();
      widget.onRequireAuth();
      return;
    }
    if (!widget.state.isCustomer) {
      showSouqToast(
        context,
        t.pick(
          'Only Customer accounts can checkout items.',
          'حسابات العملاء فقط يمكنها إضافة المنتجات وإتمام الطلب.',
        ),
        tone: SouqToastTone.info,
      );
      return;
    }
    setState(() => _adding = true);
    try {
      await widget.state.addToCart(detail.id, quantity: _qty);
      if (!mounted) return;
      showSouqToast(
        context,
        t.pick('Added $_qty item(s) to bag.', 'تمت إضافة $_qty قطعة إلى السلة.'),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _adding = false);
    }
  }

  Future<void> _submitReview() async {
    final t = widget.state.t;
    if (_titleCtrl.text.trim().isEmpty || _commentCtrl.text.trim().isEmpty) {
      showSouqToast(
        context,
        t.pick('Enter a title and review comment.', 'أدخل عنواناً وتعليقاً للتقييم.'),
        tone: SouqToastTone.warning,
      );
      return;
    }
    setState(() => _submittingReview = true);
    try {
      final updated = await widget.state.api.submitReview(
        productId: widget.productId,
        rating: _rating,
        title: _titleCtrl.text.trim(),
        comment: _commentCtrl.text.trim(),
      );
      if (!mounted) return;
      _titleCtrl.clear();
      _commentCtrl.clear();
      setState(() {
        _reviews = updated;
        _submittingReview = false;
      });
      showSouqToast(
        context,
        t.pick('Review published.', 'تم نشر تقييمك بنجاح.'),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _submittingReview = false);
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
        return Directionality(
          textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
          child: Scaffold(
            appBar: AppBar(
              title: Text(
                _detail != null
                    ? t.pick(_detail!.nameEn, _detail!.nameAr)
                    : t.pick('Object Details', 'تفاصيل المنتج'),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
              ),
              actions: [
                if (_detail != null)
                  IconButton(
                    icon: Icon(
                      widget.state.wishlistIds.contains(_detail!.id)
                          ? Icons.favorite_rounded
                          : Icons.favorite_border_rounded,
                      color: widget.state.wishlistIds.contains(_detail!.id)
                          ? SouqColors.accentTerracotta
                          : SouqColors.inkPrimary,
                    ),
                    onPressed: () async {
                      if (!widget.state.isCustomer) {
                        Navigator.of(context).pop();
                        widget.onRequireAuth();
                        return;
                      }
                      await widget.state.toggleWishlist(_detail!.id);
                    },
                  ),
              ],
            ),
            body: _loading
                ? const Center(child: CircularProgressIndicator())
                : _error != null || _detail == null
                    ? Center(
                        child: Padding(
                          padding: const EdgeInsets.all(24),
                          child: Column(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Text(_error ?? t.pick('Product not found.', 'المنتج غير موجود.')),
                              const SizedBox(height: 12),
                              ElevatedButton(
                                onPressed: _load,
                                child: Text(t.pick('Retry', 'إعادة المحاولة')),
                              ),
                            ],
                          ),
                        ),
                      )
                    : ListView(
                        padding: const EdgeInsets.all(16),
                        children: [
                          AspectRatio(
                            aspectRatio: 1.25,
                            child: SouqCachedImage(
                              resolvedUrl: widget.state.api.resolveImageUrl(_detail!.imageUrl),
                              cacheWidth: 900,
                              filterQuality: FilterQuality.medium,
                              borderRadius: BorderRadius.circular(18),
                              fallbackLabel: _detail!.sku,
                            ),
                          ),
                          const SizedBox(height: 16),
                          Wrap(
                            spacing: 8,
                            runSpacing: 6,
                            children: [
                              SouqBadge(
                                label: t.pick(_detail!.vendorNameEn, _detail!.vendorNameAr),
                                tone: SouqBadgeTone.green,
                              ),
                              SouqBadge(label: t.categoryLabel(_detail!.category)),
                              SouqBadge(label: 'SKU ${_detail!.sku}'),
                              if (_detail!.availableQuantity <= 0)
                                SouqBadge(
                                  label: t.pick('Out of Stock', 'نفد المخزون'),
                                  tone: SouqBadgeTone.danger,
                                )
                              else
                                SouqBadge(
                                  label: t.pick(
                                    '${_detail!.availableQuantity} in stock',
                                    'متاح ${_detail!.availableQuantity} قطعة',
                                  ),
                                  tone: _detail!.isLowStock
                                      ? SouqBadgeTone.terracotta
                                      : SouqBadgeTone.neutral,
                                ),
                            ],
                          ),
                          const SizedBox(height: 12),
                          Text(
                            t.pick(_detail!.nameEn, _detail!.nameAr),
                            style: const TextStyle(
                              fontSize: 22,
                              fontWeight: FontWeight.w800,
                              color: SouqColors.inkPrimary,
                            ),
                          ),
                          const SizedBox(height: 8),
                          Row(
                            crossAxisAlignment: CrossAxisAlignment.baseline,
                            textBaseline: TextBaseline.alphabetic,
                            children: [
                              Text(
                                t.formatUsd(_detail!.price),
                                style: const TextStyle(
                                  fontSize: 24,
                                  fontWeight: FontWeight.w800,
                                  color: SouqColors.brandPrimary,
                                ),
                              ),
                              const SizedBox(width: 10),
                              if (widget.state.config.paymobEnabled)
                                Text(
                                  '(${t.formatEgp(_detail!.price, widget.state.config.usdToEgpRate)})',
                                  style: const TextStyle(
                                    color: SouqColors.inkSecondary,
                                    fontSize: 13.5,
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                            ],
                          ),
                          const SizedBox(height: 12),
                          Text(
                            t.pick(_detail!.descriptionEn, _detail!.descriptionAr),
                            style: const TextStyle(
                              fontSize: 14,
                              height: 1.5,
                              color: SouqColors.inkSecondary,
                            ),
                          ),
                          const SizedBox(height: 16),
                          Row(
                            children: [
                              Expanded(
                                child: SouqKpiTile(
                                  label: t.pick('Estimated Dispatch', 'الشحن المتوقع'),
                                  value: t.pick(
                                    '${_detail!.estimatedShippingDays} days',
                                    '${_detail!.estimatedShippingDays} أيام',
                                  ),
                                ),
                              ),
                              const SizedBox(width: 10),
                              Expanded(
                                child: SouqKpiTile(
                                  label: t.pick('Returns', 'سياسة الاسترجاع'),
                                  value: t.pick(
                                    '${_detail!.returnPolicyDays} days',
                                    '${_detail!.returnPolicyDays} يوماً',
                                  ),
                                ),
                              ),
                            ],
                          ),
                          const SizedBox(height: 16),
                          if (!_detail!.vendorAcceptingOrders)
                            Padding(
                              padding: const EdgeInsets.only(bottom: 10),
                              child: SouqSectionCard(
                                color: SouqColors.statusWarningSoft,
                                padding: const EdgeInsets.all(12),
                                child: Text(
                                  t.pick(
                                    'This studio is temporarily paused and not accepting new orders.',
                                    'هذا المتجر متوقف مؤقتاً عن استقبال طلبات جديدة.',
                                  ),
                                  style: const TextStyle(
                                    color: SouqColors.statusWarning,
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                              ),
                            ),
                          SouqSectionCard(
                            padding: const EdgeInsets.all(12),
                            child: Row(
                              children: [
                                IconButton(
                                  visualDensity: VisualDensity.compact,
                                  constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                                  padding: EdgeInsets.zero,
                                  onPressed: _qty > 1 ? () => setState(() => _qty--) : null,
                                  icon: const Icon(Icons.remove_circle_outline_rounded, size: 22),
                                ),
                                SizedBox(
                                  width: 26,
                                  child: Text(
                                    '$_qty',
                                    textAlign: TextAlign.center,
                                    style: const TextStyle(
                                      fontSize: 16,
                                      fontWeight: FontWeight.w800,
                                    ),
                                  ),
                                ),
                                IconButton(
                                  visualDensity: VisualDensity.compact,
                                  constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                                  padding: EdgeInsets.zero,
                                  onPressed: _qty < _detail!.availableQuantity
                                      ? () => setState(() => _qty++)
                                      : null,
                                  icon: const Icon(Icons.add_circle_outline_rounded, size: 22),
                                ),
                                const SizedBox(width: 8),
                                Expanded(
                                  child: ElevatedButton.icon(
                                    onPressed: (_detail!.availableQuantity <= 0 ||
                                            !_detail!.vendorAcceptingOrders ||
                                            _adding)
                                        ? null
                                        : _addToBag,
                                    icon: _adding
                                        ? const SizedBox(
                                            width: 16,
                                            height: 16,
                                            child: CircularProgressIndicator(
                                              strokeWidth: 2,
                                              color: Colors.white,
                                            ),
                                          )
                                        : const Icon(Icons.shopping_bag_outlined, size: 18),
                                    label: Text(
                                      t.pick('Add to Bag', 'أضف إلى الحقيبة'),
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                    ),
                                  ),
                                ),
                              ],
                            ),
                          ),
                          const SizedBox(height: 20),
                          if (!widget.state.config.reviewsEnabled)
                            SouqSectionCard(
                              child: Text(
                                t.pick(
                                  'Customer reviews are temporarily paused by system administration.',
                                  'تقييمات المشترين متوقفة مؤقتاً من إدارة النظام.',
                                ),
                                style: const TextStyle(color: SouqColors.inkSecondary),
                              ),
                            )
                          else ...[
                            Wrap(
                              spacing: 8,
                              runSpacing: 6,
                              crossAxisAlignment: WrapCrossAlignment.center,
                              children: [
                                Text(
                                  t.pick('Verified Reviews', 'التقييمات الموثقة'),
                                  style: const TextStyle(
                                    fontSize: 17,
                                    fontWeight: FontWeight.w800,
                                  ),
                                ),
                                SouqBadge(
                                  label:
                                      '★ ${_reviews.averageRating.toStringAsFixed(1)} (${_reviews.reviewCount})',
                                  tone: SouqBadgeTone.warning,
                                ),
                              ],
                            ),
                            const SizedBox(height: 10),
                            if (_reviews.reviews.isEmpty)
                              SouqSectionCard(
                                child: Text(
                                  t.pick(
                                    'No reviews yet. Be the first buyer to review this object.',
                                    'لا توجد تقييمات بعد. كن أول من يشارك تجربته.',
                                  ),
                                  style: const TextStyle(color: SouqColors.inkSecondary),
                                ),
                              )
                            else
                              ..._reviews.reviews.map(
                                (r) => Padding(
                                  padding: const EdgeInsets.only(bottom: 10),
                                  child: SouqSectionCard(
                                    padding: const EdgeInsets.all(14),
                                    child: Column(
                                      crossAxisAlignment: CrossAxisAlignment.start,
                                      children: [
                                        Row(
                                          children: [
                                            Expanded(
                                              child: Text(
                                                r.title,
                                                style: const TextStyle(
                                                  fontWeight: FontWeight.w700,
                                                  fontSize: 14,
                                                ),
                                              ),
                                            ),
                                            const SizedBox(width: 8),
                                            Text(
                                              '★ ${r.rating}/5',
                                              style: const TextStyle(
                                                color: SouqColors.statusWarning,
                                                fontWeight: FontWeight.w700,
                                              ),
                                            ),
                                          ],
                                        ),
                                        const SizedBox(height: 4),
                                        Text(
                                          r.comment,
                                          style: const TextStyle(
                                            color: SouqColors.inkSecondary,
                                            fontSize: 13,
                                          ),
                                        ),
                                        const SizedBox(height: 6),
                                        Wrap(
                                          spacing: 8,
                                          runSpacing: 4,
                                          crossAxisAlignment: WrapCrossAlignment.center,
                                          children: [
                                            Text(
                                              '${r.authorName} · ${t.formatDate(r.createdAtUtc)}',
                                              style: const TextStyle(
                                                color: SouqColors.inkMuted,
                                                fontSize: 11.5,
                                                fontWeight: FontWeight.w600,
                                              ),
                                            ),
                                            if (r.isVerifiedPurchase)
                                              SouqBadge(
                                                label: t.pick('Verified Buyer', 'مشتري موثق'),
                                                tone: SouqBadgeTone.green,
                                              ),
                                          ],
                                        ),
                                      ],
                                    ),
                                  ),
                                ),
                              ),
                            if (!widget.state.config.reviewsEnabled)
                              SouqSectionCard(
                                child: Text(
                                  t.pick(
                                    'Customer reviews are temporarily paused by system administration.',
                                    'تقييمات المشترين متوقفة مؤقتاً من إدارة النظام.',
                                  ),
                                  style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12.5),
                                ),
                              )
                            else if (!widget.state.isCustomer)
                              SouqSectionCard(
                                child: Text(
                                  t.pick(
                                    'Sign in with a shopper account to write a product review.',
                                    'سجّل الدخول بحساب مشتري لإضافة تقييم للمنتج.',
                                  ),
                                  style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12.5),
                                ),
                              ),
                            if (widget.state.isCustomer && widget.state.config.reviewsEnabled) ...[
                              const SizedBox(height: 8),
                              SouqSectionCard(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      t.pick('Write a Review', 'أضف تقييمك'),
                                      style: const TextStyle(
                                        fontWeight: FontWeight.w700,
                                        fontSize: 15,
                                      ),
                                    ),
                                    const SizedBox(height: 8),
                                    Row(
                                      children: List.generate(5, (index) {
                                        final star = index + 1;
                                        return IconButton(
                                          visualDensity: VisualDensity.compact,
                                          icon: Icon(
                                            star <= _rating
                                                ? Icons.star_rounded
                                                : Icons.star_border_rounded,
                                            color: SouqColors.statusWarning,
                                          ),
                                          onPressed: () => setState(() => _rating = star),
                                        );
                                      }),
                                    ),
                                    TextField(
                                      controller: _titleCtrl,
                                      decoration: InputDecoration(
                                        labelText: t.pick('Headline', 'عنوان التقييم'),
                                      ),
                                    ),
                                    const SizedBox(height: 8),
                                    TextField(
                                      controller: _commentCtrl,
                                      maxLines: 3,
                                      decoration: InputDecoration(
                                        labelText: t.pick('Your experience', 'تفاصيل التجربة'),
                                      ),
                                    ),
                                    const SizedBox(height: 10),
                                    Align(
                                      alignment: AlignmentDirectional.centerEnd,
                                      child: ElevatedButton(
                                        onPressed: _submittingReview ? null : _submitReview,
                                        child: Text(
                                          _submittingReview
                                              ? t.pick('Publishing...', 'جارٍ النشر...')
                                              : t.pick('Submit Review', 'نشر التقييم'),
                                        ),
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            ],
                          ],
                          const SizedBox(height: 24),
                        ],
                      ),
          ),
        );
      },
    );
  }
}
