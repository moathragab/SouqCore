import 'dart:async';
import 'package:flutter/foundation.dart' show kDebugMode;
import 'package:material_ui/material_ui.dart';
import '../core/api_client.dart';
import '../core/app_state.dart';
import '../core/models.dart';
import '../core/theme.dart';
import '../widgets/souq_widgets.dart';
import 'product_detail_screen.dart';

class StorefrontScreen extends StatefulWidget {
  final SouqAppState state;
  final VoidCallback onRequireAuth;

  const StorefrontScreen({
    super.key,
    required this.state,
    required this.onRequireAuth,
  });

  @override
  State<StorefrontScreen> createState() => _StorefrontScreenState();
}

class _StorefrontScreenState extends State<StorefrontScreen> {
  static const _categories = ['', 'Audio', 'Workspace', 'Optics', 'Lighting', 'Coffee'];

  final TextEditingController _searchCtrl = TextEditingController();
  Timer? _debounce;

  List<VendorSummary> _vendors = const [];
  List<ProductSummary> _products = const [];
  int _totalCount = 0;

  String _selectedCategory = '';
  String? _selectedVendorId;
  double? _minPrice;
  double? _maxPrice;
  bool _inStockOnly = false;
  String _sortBy = 'featured';

  bool _loading = true;
  String? _error;
  String? _busyProductId;
  int _lastCatalogNonce = 0;

  @override
  void initState() {
    super.initState();
    _lastCatalogNonce = widget.state.catalogRefreshNonce;
    widget.state.addListener(_onStateChanged);
    _loadInitial();
  }

  @override
  void dispose() {
    widget.state.removeListener(_onStateChanged);
    _debounce?.cancel();
    _searchCtrl.dispose();
    super.dispose();
  }

  void _onStateChanged() {
    if (widget.state.catalogRefreshNonce != _lastCatalogNonce) {
      _lastCatalogNonce = widget.state.catalogRefreshNonce;
      unawaited(_loadProducts());
    }
  }

  Future<void> _loadInitial() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    unawaited(widget.state.refreshPublicConfig());
    try {
      final results = await Future.wait([
        widget.state.api.fetchVendors(),
        widget.state.api.fetchProducts(
          searchText: _searchCtrl.text,
          category: _selectedCategory,
          vendorStoreId: _selectedVendorId,
          minPrice: _minPrice,
          maxPrice: _maxPrice,
          inStockOnly: _inStockOnly,
          sortBy: _sortBy,
          pageSize: 32,
        ),
      ]);
      if (!mounted) return;
      final vendors = results[0] as List<VendorSummary>;
      final paged = results[1] as PagedProducts;
      setState(() {
        _vendors = vendors.where((v) => v.status == 'Approved').toList();
        _products = paged.items;
        _totalCount = paged.totalCount;
        _loading = false;
      });
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = widget.state.t.resolveError(e.code, e.message);
        _loading = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _error = widget.state.t.resolveError('NETWORK_ERROR', '');
        _loading = false;
      });
    }
  }

  Future<void> _loadProducts() async {
    try {
      final paged = await widget.state.api.fetchProducts(
        searchText: _searchCtrl.text,
        category: _selectedCategory,
        vendorStoreId: _selectedVendorId,
        minPrice: _minPrice,
        maxPrice: _maxPrice,
        inStockOnly: _inStockOnly,
        sortBy: _sortBy,
        pageSize: 32,
      );
      if (!mounted) return;
      setState(() {
        _products = paged.items;
        _totalCount = paged.totalCount;
        _error = null;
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

  void _onSearchChanged(String _) {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 300), () {
      if (mounted) _loadProducts();
    });
  }

  Future<void> _handleAddToCart(ProductSummary product) async {
    final t = widget.state.t;
    if (!widget.state.isAuthenticated) {
      widget.onRequireAuth();
      return;
    }
    if (!widget.state.isCustomer) {
      showSouqToast(
        context,
        t.pick(
          'Sign in with a Customer account to add items to your bag.',
          'سجّل الدخول بحساب عميل لإضافة المنتجات إلى السلة.',
        ),
        tone: SouqToastTone.info,
      );
      return;
    }

    setState(() => _busyProductId = product.id);
    try {
      await widget.state.addToCart(product.id, quantity: 1);
      if (!mounted) return;
      showSouqToast(
        context,
        t.pick(
          'Added ${product.nameEn} to bag.',
          'تمت إضافة ${product.nameAr.isNotEmpty ? product.nameAr : product.nameEn} إلى السلة.',
        ),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _busyProductId = null);
    }
  }

  Future<void> _handleToggleWishlist(ProductSummary product) async {
    final t = widget.state.t;
    if (!widget.state.isCustomer) {
      widget.onRequireAuth();
      return;
    }
    try {
      final added = await widget.state.toggleWishlist(product.id);
      if (!mounted) return;
      showSouqToast(
        context,
        added
            ? t.pick('Saved to wishlist.', 'تم الحفظ في المفضلة.')
            : t.pick('Removed from wishlist.', 'تمت الإزالة من المفضلة.'),
        tone: added ? SouqToastTone.success : SouqToastTone.info,
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    }
  }

  Future<void> _handleSetCartQty(ProductSummary product, int targetQty) async {
    setState(() => _busyProductId = product.id);
    try {
      await widget.state.updateCartQuantity(product.id, targetQty);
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

  Future<void> _openPriceFilterSheet() async {
    final t = widget.state.t;
    double? minP = _minPrice;
    double? maxP = _maxPrice;
    bool inStock = _inStockOnly;
    String sort = _sortBy;

    final applied = await showModalBottomSheet<bool>(
      context: context,
      backgroundColor: SouqColors.bgCanvas,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => StatefulBuilder(
        builder: (context, setModalState) => Directionality(
          textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
          child: SafeArea(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(
                    t.pick('Filter & Price', 'التصفية والسعر'),
                    style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
                  ),
                  const SizedBox(height: 12),
                  Text(
                    t.pick('Price Tier', 'الفئة السعرية'),
                    style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13.5),
                  ),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      ChoiceChip(
                        label: Text(t.pick('All Prices', 'كل الأسعار')),
                        selected: minP == null && maxP == null,
                        onSelected: (_) => setModalState(() {
                          minP = null;
                          maxP = null;
                        }),
                      ),
                      ChoiceChip(
                        label: Text(t.pick('Under \$100', 'أقل من \$100')),
                        selected: minP == null && maxP == 100,
                        onSelected: (_) => setModalState(() {
                          minP = null;
                          maxP = 100;
                        }),
                      ),
                      ChoiceChip(
                        label: const Text('\$100 – \$250'),
                        selected: minP == 100 && maxP == 250,
                        onSelected: (_) => setModalState(() {
                          minP = 100;
                          maxP = 250;
                        }),
                      ),
                      ChoiceChip(
                        label: Text(t.pick('\$250+', 'أكثر من \$250')),
                        selected: minP == 250 && maxP == null,
                        onSelected: (_) => setModalState(() {
                          minP = 250;
                          maxP = null;
                        }),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    value: inStock,
                    title: Text(t.pick('In-stock items only', 'المنتجات المتوفرة فقط')),
                    onChanged: (v) => setModalState(() => inStock = v),
                  ),
                  const SizedBox(height: 8),
                  DropdownButtonFormField<String>(
                    initialValue: sort,
                    isExpanded: true,
                    decoration: InputDecoration(labelText: t.pick('Sort Order', 'الترتيب')),
                    items: [
                      DropdownMenuItem(
                        value: 'featured',
                        child: Text(t.pick('Featured', 'المميزة')),
                      ),
                      DropdownMenuItem(
                        value: 'newest',
                        child: Text(t.pick('Newest', 'الأحدث')),
                      ),
                      DropdownMenuItem(
                        value: 'price_asc',
                        child: Text(t.pick('Price: Low to High', 'السعر: الأقل أولاً')),
                      ),
                      DropdownMenuItem(
                        value: 'price_desc',
                        child: Text(t.pick('Price: High to Low', 'السعر: الأعلى أولاً')),
                      ),
                    ],
                    onChanged: (val) {
                      if (val != null) setModalState(() => sort = val);
                    },
                  ),
                  const SizedBox(height: 14),
                  Row(
                    children: [
                      Expanded(
                        child: OutlinedButton(
                          onPressed: () {
                            setModalState(() {
                              minP = null;
                              maxP = null;
                              inStock = false;
                              sort = 'featured';
                            });
                          },
                          child: Text(t.pick('Reset', 'إعادة ضبط')),
                        ),
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: ElevatedButton(
                          onPressed: () => Navigator.of(context).pop(true),
                          child: Text(t.pick('Apply', 'تطبيق')),
                        ),
                      ),
                    ],
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );

    if (applied == true && mounted) {
      setState(() {
        _minPrice = minP;
        _maxPrice = maxP;
        _inStockOnly = inStock;
        _sortBy = sort;
      });
      unawaited(_loadProducts());
    }
  }

  Future<void> _openDetail(ProductSummary product) async {
    widget.state.recordRecentlyViewed(product);
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => ProductDetailScreen(
          state: widget.state,
          productId: product.id,
          onRequireAuth: widget.onRequireAuth,
        ),
      ),
    );
    if (mounted) {
      unawaited(_loadProducts());
    }
  }

  Future<void> _openServerUrlDialog() async {
    final t = widget.state.t;
    final ctrl = TextEditingController(text: widget.state.api.baseUrl);
    final result = await showDialog<String>(
      context: context,
      builder: (_) => Directionality(
        textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
        child: AlertDialog(
          title: Text(t.pick('Backend Server URL', 'رابط الخادم (Server URL)')),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                t.pick(
                  'Use 10.0.2.2 for Android Emulator, localhost with adb reverse over USB, or your PC LAN IP (http://192.168.x.x:5265).',
                  'استخدم 10.0.2.2 للمحاكي، أو localhost مع adb reverse عبر USB، أو عنوان IP للشبكة المحلية.',
                ),
                style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12.5),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: ctrl,
                decoration: const InputDecoration(hintText: 'http://192.168.1.10:5265'),
              ),
              const SizedBox(height: 10),
              Wrap(
                spacing: 6,
                runSpacing: 6,
                children: [
                  ActionChip(
                    label: const Text('10.0.2.2:5265'),
                    onPressed: () => ctrl.text = 'http://10.0.2.2:5265',
                  ),
                  ActionChip(
                    label: const Text('localhost:5265'),
                    onPressed: () => ctrl.text = 'http://localhost:5265',
                  ),
                  ActionChip(
                    label: const Text('localhost:5261'),
                    onPressed: () => ctrl.text = 'http://localhost:5261',
                  ),
                ],
              ),
            ],
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(context).pop(''),
              child: Text(t.pick('Auto Detect', 'اكتشاف تلقائي')),
            ),
            TextButton(
              onPressed: () => Navigator.of(context).pop(),
              child: Text(t.pick('Cancel', 'إلغاء')),
            ),
            ElevatedButton(
              onPressed: () => Navigator.of(context).pop(ctrl.text.trim()),
              child: Text(t.pick('Connect', 'اتصال')),
            ),
          ],
        ),
      ),
    );
    ctrl.dispose();
    if (result != null) {
      await widget.state.updateServerBaseUrl(result);
      await _loadInitial();
    }
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.state,
      builder: (context, _) {
        final t = widget.state.t;
        final config = widget.state.config;
        final width = MediaQuery.of(context).size.width;
        final crossAxisCount = width >= 1040 ? 4 : (width >= 680 ? 3 : 2);
        final textScale = (MediaQuery.textScalerOf(context).scale(14) / 14).clamp(1.0, 1.45);
        final tileWidth = (width - 32 - (crossAxisCount - 1) * 12) / crossAxisCount;
        final imageHeight = (tileWidth - 20) / 1.18;
        final mainAxisExtent = imageHeight + 138 * textScale;

        return RefreshIndicator(
          color: SouqColors.brandPrimary,
          onRefresh: _loadInitial,
          child: CustomScrollView(
            slivers: [
              SliverToBoxAdapter(
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      if (config.maintenanceModeEnabled) ...[
                        _BannerTile(
                          icon: Icons.construction_rounded,
                          bg: SouqColors.statusWarningSoft,
                          fg: SouqColors.statusWarning,
                          text: t.pick(
                            'Maintenance mode is active: catalog browsing works, checkout is temporarily paused.',
                            'وضع الصيانة نشط: التصفح متاح بينما إتمام الطلبات متوقف مؤقتاً.',
                          ),
                        ),
                        const SizedBox(height: 8),
                      ],
                      if (config.announcementEnabled &&
                          (config.announcementEn.isNotEmpty || config.announcementAr.isNotEmpty)) ...[
                        _BannerTile(
                          icon: Icons.campaign_outlined,
                          bg: SouqColors.brandPrimarySoft,
                          fg: SouqColors.brandPrimary,
                          text: t.pick(config.announcementEn, config.announcementAr),
                        ),
                        const SizedBox(height: 8),
                      ],
                      if (widget.state.liveBannerMessage != null) ...[
                        _BannerTile(
                          icon: Icons.bolt_rounded,
                          bg: SouqColors.accentTerracottaSoft,
                          fg: SouqColors.accentTerracotta,
                          text: widget.state.liveBannerMessage!,
                          onDismiss: widget.state.clearLiveBanner,
                        ),
                        const SizedBox(height: 8),
                      ],
                      Container(
                        padding: const EdgeInsets.all(18),
                        decoration: BoxDecoration(
                          borderRadius: BorderRadius.circular(18),
                          border: Border.all(color: SouqColors.borderSubtle),
                          gradient: const LinearGradient(
                            colors: [
                              Color(0xFFEFEAE0),
                              Color(0xFFF7F5F0),
                              Color(0xFFE9EFE9),
                            ],
                            begin: Alignment.topLeft,
                            end: Alignment.bottomRight,
                          ),
                        ),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            SizedBox(
                              width: double.infinity,
                              child: Wrap(
                                alignment: WrapAlignment.spaceBetween,
                                crossAxisAlignment: WrapCrossAlignment.center,
                                spacing: 8,
                                runSpacing: 6,
                                children: [
                                  SouqBadge(
                                    label: t.pick(
                                      'Curated Independent Studios',
                                      'متاجر مستقلة منتقاة بعناية',
                                    ),
                                    tone: SouqBadgeTone.green,
                                  ),
                                  Text(
                                    t.pick('$_totalCount products', '$_totalCount منتج'),
                                    style: const TextStyle(
                                      color: SouqColors.inkMuted,
                                      fontSize: 12,
                                      fontWeight: FontWeight.w600,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                            const SizedBox(height: 12),
                            Text(
                              t.pick(
                                'Objects built to endure, direct from independent studios.',
                                'منتجات صُممت لتدوم، مباشرة من متاجر مستقلة.',
                              ),
                              style: const TextStyle(
                                fontSize: 21,
                                height: 1.24,
                                fontWeight: FontWeight.w800,
                                color: SouqColors.inkPrimary,
                              ),
                            ),
                            const SizedBox(height: 8),
                            Text(
                              t.pick(
                                'Discover studio-grade audio, workspace essentials, precision optics, architectural lighting, and specialty coffee from verified makers — unified in one seamless bag with buyer protection.',
                                'اكتشف الصوتيات الفاخرة وتجهيزات المكتب والعدسات والإضاءة المعمارية والقهوة المختصة من متاجر معتمدة في سلة تسوق واحدة مع حماية كاملة للمشتري.',
                              ),
                              style: const TextStyle(
                                fontSize: 12.8,
                                height: 1.48,
                                color: SouqColors.inkSecondary,
                              ),
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(height: 12),
                      TextField(
                        controller: _searchCtrl,
                        onChanged: _onSearchChanged,
                        textInputAction: TextInputAction.search,
                        onSubmitted: (_) => _loadProducts(),
                        decoration: InputDecoration(
                          hintText: t.pick(
                            'Search objects, SKUs, or studios...',
                            'ابحث عن منتج أو رمز SKU أو متجر...',
                          ),
                          prefixIcon: const Icon(Icons.search_rounded, size: 20),
                          suffixIcon: _searchCtrl.text.isNotEmpty
                              ? IconButton(
                                  icon: const Icon(Icons.close_rounded, size: 18),
                                  onPressed: () {
                                    _searchCtrl.clear();
                                    _loadProducts();
                                  },
                                )
                              : null,
                        ),
                      ),
                      const SizedBox(height: 10),
                      SizedBox(
                        height: 42,
                        child: ListView.separated(
                          scrollDirection: Axis.horizontal,
                          itemCount: _categories.length,
                          separatorBuilder: (_, _) => const SizedBox(width: 8),
                          itemBuilder: (_, idx) {
                            final cat = _categories[idx];
                            final selected = _selectedCategory == cat;
                            return ChoiceChip(
                              label: Text(
                                cat.isEmpty ? t.pick('All', 'الكل') : t.categoryLabel(cat),
                              ),
                              selected: selected,
                              onSelected: (_) {
                                setState(() => _selectedCategory = cat);
                                _loadProducts();
                              },
                            );
                          },
                        ),
                      ),
                      if (_vendors.isNotEmpty) ...[
                        const SizedBox(height: 10),
                        SizedBox(
                          height: 72,
                          child: ListView.separated(
                            scrollDirection: Axis.horizontal,
                            itemCount: _vendors.length + 1,
                            separatorBuilder: (_, _) => const SizedBox(width: 8),
                            itemBuilder: (_, idx) {
                              if (idx == 0) {
                                final selected = _selectedVendorId == null;
                                return _StudioSpotlightCard(
                                  title: t.pick('All Studios', 'كل المتاجر'),
                                  subtitle: t.pick('$_totalCount curated objects', '$_totalCount منتج متاح'),
                                  selected: selected,
                                  onTap: () {
                                    setState(() => _selectedVendorId = null);
                                    _loadProducts();
                                  },
                                );
                              }
                              final vendor = _vendors[idx - 1];
                              final selected = _selectedVendorId == vendor.id;
                              final city = vendor.originCity ?? 'Cairo';
                              final sla = t.pick(
                                '$city · Ships ${vendor.estimatedShippingDays}d',
                                '$city · شحن ${vendor.estimatedShippingDays} يوم',
                              );
                              return _StudioSpotlightCard(
                                title: t.pick(vendor.nameEn, vendor.nameAr),
                                subtitle: sla,
                                selected: selected,
                                paused: !vendor.isAcceptingOrders,
                                onTap: () {
                                  setState(() => _selectedVendorId = selected ? null : vendor.id);
                                  _loadProducts();
                                },
                              );
                            },
                          ),
                        ),
                      ],
                      if (widget.state.recentlyViewed.isNotEmpty) ...[
                        const SizedBox(height: 10),
                        Text(
                          t.pick('Recently Viewed', 'شوهد مؤخراً'),
                          style: const TextStyle(
                            fontSize: 12.5,
                            fontWeight: FontWeight.w800,
                            color: SouqColors.inkSecondary,
                          ),
                        ),
                        const SizedBox(height: 6),
                        SizedBox(
                          height: 66,
                          child: ListView.separated(
                            scrollDirection: Axis.horizontal,
                            itemCount: widget.state.recentlyViewed.length,
                            separatorBuilder: (_, _) => const SizedBox(width: 8),
                            itemBuilder: (_, idx) {
                              final recent = widget.state.recentlyViewed[idx];
                              return InkWell(
                                borderRadius: BorderRadius.circular(12),
                                onTap: () => _openDetail(recent),
                                child: Container(
                                  width: 178,
                                  padding: const EdgeInsets.all(6),
                                  decoration: BoxDecoration(
                                    color: SouqColors.bgSurface,
                                    borderRadius: BorderRadius.circular(12),
                                    border: Border.all(color: SouqColors.borderSubtle),
                                  ),
                                  child: Row(
                                    children: [
                                      SouqCachedImage(
                                        resolvedUrl: widget.state.api.resolveImageUrl(recent.imageUrl),
                                        cacheWidth: 160,
                                        width: 48,
                                        height: 48,
                                        borderRadius: BorderRadius.circular(8),
                                        fallbackLabel: recent.sku,
                                      ),
                                      const SizedBox(width: 8),
                                      Expanded(
                                        child: Column(
                                          crossAxisAlignment: CrossAxisAlignment.start,
                                          mainAxisAlignment: MainAxisAlignment.center,
                                          children: [
                                            Text(
                                              t.pick(recent.nameEn, recent.nameAr),
                                              maxLines: 1,
                                              overflow: TextOverflow.ellipsis,
                                              style: const TextStyle(
                                                fontSize: 11.5,
                                                fontWeight: FontWeight.w700,
                                              ),
                                            ),
                                            Text(
                                              t.formatUsd(recent.price),
                                              style: const TextStyle(
                                                fontSize: 11.5,
                                                fontWeight: FontWeight.w800,
                                                color: SouqColors.brandPrimary,
                                              ),
                                            ),
                                          ],
                                        ),
                                      ),
                                    ],
                                  ),
                                ),
                              );
                            },
                          ),
                        ),
                      ],
                      const SizedBox(height: 8),
                      SizedBox(
                        width: double.infinity,
                        child: Wrap(
                          alignment: WrapAlignment.spaceBetween,
                          crossAxisAlignment: WrapCrossAlignment.center,
                          spacing: 8,
                          runSpacing: 6,
                          children: [
                            Wrap(
                              spacing: 6,
                              runSpacing: 6,
                              children: [
                                ActionChip(
                                  avatar: const Icon(Icons.tune_rounded, size: 16),
                                  label: Text(
                                    (_minPrice != null || _maxPrice != null)
                                        ? t.pick('Price Active', 'فلتر السعر')
                                        : t.pick('Filters', 'تصفية'),
                                  ),
                                  onPressed: _openPriceFilterSheet,
                                ),
                                FilterChip(
                                  label: Text(t.pick('In stock only', 'المتوفر فقط')),
                                  selected: _inStockOnly,
                                  onSelected: (v) {
                                    setState(() => _inStockOnly = v);
                                    _loadProducts();
                                  },
                                ),
                              ],
                            ),
                            DropdownButton<String>(
                              value: _sortBy,
                              underline: const SizedBox.shrink(),
                              borderRadius: BorderRadius.circular(12),
                              style: const TextStyle(
                                fontSize: 12.5,
                                fontWeight: FontWeight.w600,
                                color: SouqColors.inkPrimary,
                              ),
                              items: [
                                DropdownMenuItem(
                                  value: 'featured',
                                  child: Text(t.pick('Featured', 'المميزة')),
                                ),
                                DropdownMenuItem(
                                  value: 'newest',
                                  child: Text(t.pick('Newest', 'الأحدث')),
                                ),
                                DropdownMenuItem(
                                  value: 'price_asc',
                                  child: Text(t.pick('Price: Low to High', 'السعر: الأقل أولاً')),
                                ),
                                DropdownMenuItem(
                                  value: 'price_desc',
                                  child: Text(t.pick('Price: High to Low', 'السعر: الأعلى أولاً')),
                                ),
                              ],
                              onChanged: (val) {
                                if (val == null) return;
                                setState(() => _sortBy = val);
                                _loadProducts();
                              },
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ),
              if (_loading)
                const SliverFillRemaining(
                  hasScrollBody: false,
                  child: Center(child: CircularProgressIndicator()),
                )
              else if (_error != null)
                SliverFillRemaining(
                  hasScrollBody: false,
                  child: Center(
                    child: Padding(
                      padding: const EdgeInsets.all(24),
                      child: Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          const Icon(Icons.wifi_off_rounded, size: 40, color: SouqColors.inkMuted),
                          const SizedBox(height: 10),
                          Text(
                            _error!,
                            textAlign: TextAlign.center,
                            style: const TextStyle(color: SouqColors.inkSecondary),
                          ),
                          if (kDebugMode) ...[
                            const SizedBox(height: 6),
                            Text(
                              widget.state.api.baseUrl,
                              textAlign: TextAlign.center,
                              style: const TextStyle(
                                color: SouqColors.inkMuted,
                                fontSize: 11.5,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                          ],
                          const SizedBox(height: 14),
                          Wrap(
                            alignment: WrapAlignment.center,
                            spacing: 8,
                            runSpacing: 8,
                            children: [
                              ElevatedButton.icon(
                                onPressed: _loadInitial,
                                icon: const Icon(Icons.refresh_rounded, size: 18),
                                label: Text(t.pick('Retry', 'إعادة المحاولة')),
                              ),
                              if (kDebugMode)
                                OutlinedButton.icon(
                                  onPressed: _openServerUrlDialog,
                                  icon: const Icon(Icons.dns_outlined, size: 18),
                                  label: Text(t.pick('Server URL', 'رابط السيرفر')),
                                ),
                            ],
                          ),
                        ],
                      ),
                    ),
                  ),
                )
              else if (_products.isEmpty)
                SliverFillRemaining(
                  hasScrollBody: false,
                  child: Center(
                    child: Padding(
                      padding: const EdgeInsets.all(24),
                      child: Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          const Icon(Icons.search_off_rounded, size: 40, color: SouqColors.inkMuted),
                          const SizedBox(height: 10),
                          Text(
                            t.pick(
                              'No objects match these filters.',
                              'لا توجد منتجات مطابقة لخيارات البحث.',
                            ),
                            style: const TextStyle(color: SouqColors.inkSecondary),
                          ),
                        ],
                      ),
                    ),
                  ),
                )
              else
                SliverPadding(
                  padding: const EdgeInsets.fromLTRB(16, 4, 16, 24),
                  sliver: SliverGrid(
                    gridDelegate: SliverGridDelegateWithFixedCrossAxisCount(
                      crossAxisCount: crossAxisCount,
                      crossAxisSpacing: 12,
                      mainAxisSpacing: 12,
                      mainAxisExtent: mainAxisExtent,
                    ),
                    delegate: SliverChildBuilderDelegate(
                      (context, index) {
                        final item = _products[index];
                        final wishlisted = widget.state.wishlistIds.contains(item.id);
                        final bagQty = widget.state.isCustomer
                            ? widget.state.cartQuantityFor(item.id)
                            : 0;
                        return _ProductCard(
                          product: item,
                          state: widget.state,
                          wishlisted: wishlisted,
                          bagQuantity: bagQty,
                          busy: _busyProductId == item.id,
                          onOpen: () => _openDetail(item),
                          onAddToCart: () => _handleAddToCart(item),
                          onSetBagQty: (q) => _handleSetCartQty(item, q),
                          onToggleWishlist: () => _handleToggleWishlist(item),
                        );
                      },
                      childCount: _products.length,
                    ),
                  ),
                ),
            ],
          ),
        );
      },
    );
  }
}

class _BannerTile extends StatelessWidget {
  final IconData icon;
  final Color bg;
  final Color fg;
  final String text;
  final VoidCallback? onDismiss;

  const _BannerTile({
    required this.icon,
    required this.bg,
    required this.fg,
    required this.text,
    this.onDismiss,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: fg.withValues(alpha: 0.25)),
      ),
      child: Row(
        children: [
          Icon(icon, size: 18, color: fg),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              text,
              style: TextStyle(color: fg, fontSize: 12.5, fontWeight: FontWeight.w600),
            ),
          ),
          if (onDismiss != null)
            IconButton(
              icon: Icon(Icons.close_rounded, size: 16, color: fg),
              visualDensity: VisualDensity.compact,
              onPressed: onDismiss,
            ),
        ],
      ),
    );
  }
}

class _StudioSpotlightCard extends StatelessWidget {
  final String title;
  final String subtitle;
  final bool selected;
  final bool paused;
  final VoidCallback onTap;

  const _StudioSpotlightCard({
    required this.title,
    required this.subtitle,
    required this.selected,
    this.paused = false,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Material(
      color: selected ? SouqColors.brandPrimarySoft : SouqColors.bgSurface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: BorderSide(
          color: selected ? SouqColors.brandPrimary : SouqColors.borderSubtle,
          width: selected ? 1.5 : 1,
        ),
      ),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Container(
          width: 176,
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      title,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 12.5,
                        fontWeight: FontWeight.w800,
                        color: selected ? SouqColors.brandPrimary : SouqColors.inkPrimary,
                      ),
                    ),
                  ),
                  if (paused)
                    Container(
                      width: 7,
                      height: 7,
                      decoration: const BoxDecoration(
                        color: SouqColors.statusWarning,
                        shape: BoxShape.circle,
                      ),
                    ),
                ],
              ),
              const SizedBox(height: 3),
              Text(
                subtitle,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(
                  fontSize: 11,
                  color: SouqColors.inkSecondary,
                  fontWeight: FontWeight.w500,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _ProductCard extends StatelessWidget {
  final ProductSummary product;
  final SouqAppState state;
  final bool wishlisted;
  final int bagQuantity;
  final bool busy;
  final VoidCallback onOpen;
  final VoidCallback onAddToCart;
  final void Function(int qty) onSetBagQty;
  final VoidCallback onToggleWishlist;

  const _ProductCard({
    required this.product,
    required this.state,
    required this.wishlisted,
    required this.bagQuantity,
    required this.busy,
    required this.onOpen,
    required this.onAddToCart,
    required this.onSetBagQty,
    required this.onToggleWishlist,
  });

  @override
  Widget build(BuildContext context) {
    final t = state.t;
    final outOfStock = product.availableQuantity <= 0;
    final imageUrl = state.api.resolveImageUrl(product.imageUrl);

    return Material(
      color: SouqColors.bgSurface,
      borderRadius: BorderRadius.circular(16),
      child: InkWell(
        onTap: onOpen,
        borderRadius: BorderRadius.circular(16),
        child: Container(
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(16),
            border: Border.all(color: SouqColors.borderSubtle),
          ),
          padding: const EdgeInsets.all(10),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              AspectRatio(
                aspectRatio: 1.18,
                child: Stack(
                  fit: StackFit.expand,
                  children: [
                    SouqCachedImage(
                      resolvedUrl: imageUrl,
                      cacheWidth: 420,
                      borderRadius: BorderRadius.circular(12),
                      fallbackLabel: product.sku,
                    ),
                    PositionedDirectional(
                      top: 6,
                      end: 6,
                      child: Material(
                        color: Colors.white.withValues(alpha: 0.94),
                        shape: const CircleBorder(),
                        child: InkWell(
                          customBorder: const CircleBorder(),
                          onTap: onToggleWishlist,
                          child: SizedBox(
                            width: 30,
                            height: 30,
                            child: Icon(
                              wishlisted ? Icons.favorite_rounded : Icons.favorite_border_rounded,
                              size: 16,
                              color: wishlisted
                                  ? SouqColors.accentTerracotta
                                  : SouqColors.inkSecondary,
                            ),
                          ),
                        ),
                      ),
                    ),
                    if (outOfStock)
                      PositionedDirectional(
                        bottom: 6,
                        start: 6,
                        end: 40,
                        child: Align(
                          alignment: AlignmentDirectional.bottomStart,
                          child: SouqBadge(
                            label: t.pick('Sold out', 'نفد'),
                            tone: SouqBadgeTone.danger,
                          ),
                        ),
                      )
                    else if (product.isLowStock)
                      PositionedDirectional(
                        bottom: 6,
                        start: 6,
                        end: 40,
                        child: Align(
                          alignment: AlignmentDirectional.bottomStart,
                          child: SouqBadge(
                            label: t.pick('Low stock', 'محدود'),
                            tone: SouqBadgeTone.terracotta,
                          ),
                        ),
                      ),
                  ],
                ),
              ),
              const SizedBox(height: 8),
              Text(
                t.pick(product.vendorNameEn, product.vendorNameAr),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(
                  color: SouqColors.inkMuted,
                  fontSize: 10.5,
                  fontWeight: FontWeight.w700,
                ),
              ),
              const SizedBox(height: 2),
              Text(
                t.pick(product.nameEn, product.nameAr),
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(
                  color: SouqColors.inkPrimary,
                  fontSize: 13,
                  height: 1.2,
                  fontWeight: FontWeight.w700,
                ),
              ),
              const Spacer(),
              if (product.reviewCount > 0)
                Padding(
                  padding: const EdgeInsets.only(bottom: 4),
                  child: Row(
                    children: [
                      const Icon(Icons.star_rounded, size: 14, color: SouqColors.statusWarning),
                      const SizedBox(width: 2),
                      Text(
                        '${product.averageRating.toStringAsFixed(1)} (${product.reviewCount})',
                        style: const TextStyle(
                          fontSize: 11,
                          color: SouqColors.inkSecondary,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ],
                  ),
                ),
              Row(
                crossAxisAlignment: CrossAxisAlignment.center,
                children: [
                  Expanded(
                    child: Align(
                      alignment: AlignmentDirectional.centerStart,
                      child: FittedBox(
                        fit: BoxFit.scaleDown,
                        alignment: AlignmentDirectional.centerStart,
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Text(
                              t.formatUsd(product.price),
                              style: const TextStyle(
                                color: SouqColors.brandPrimary,
                                fontWeight: FontWeight.w800,
                                fontSize: 14,
                              ),
                            ),
                            if (state.config.paymobEnabled)
                              Text(
                                t.formatEgp(product.price, state.config.usdToEgpRate),
                                maxLines: 1,
                                style: const TextStyle(
                                  color: SouqColors.inkMuted,
                                  fontSize: 10,
                                ),
                              ),
                          ],
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(width: 4),
                  if (bagQuantity > 0 && !outOfStock)
                    Container(
                      height: 30,
                      decoration: BoxDecoration(
                        color: SouqColors.brandPrimarySoft,
                        borderRadius: BorderRadius.circular(999),
                        border: Border.all(color: SouqColors.brandPrimary.withValues(alpha: 0.35)),
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          InkWell(
                            borderRadius: BorderRadius.circular(999),
                            onTap: busy ? null : () => onSetBagQty(bagQuantity - 1),
                            child: const Padding(
                              padding: EdgeInsets.symmetric(horizontal: 5, vertical: 4),
                              child: Icon(
                                Icons.remove_rounded,
                                size: 14,
                                color: SouqColors.brandPrimary,
                              ),
                            ),
                          ),
                          Text(
                            '$bagQuantity',
                            style: const TextStyle(
                              fontSize: 11.5,
                              fontWeight: FontWeight.w800,
                              color: SouqColors.brandPrimary,
                            ),
                          ),
                          InkWell(
                            borderRadius: BorderRadius.circular(999),
                            onTap: (busy || bagQuantity >= product.availableQuantity)
                                ? null
                                : () => onSetBagQty(bagQuantity + 1),
                            child: const Padding(
                              padding: EdgeInsets.symmetric(horizontal: 5, vertical: 4),
                              child: Icon(
                                Icons.add_rounded,
                                size: 14,
                                color: SouqColors.brandPrimary,
                              ),
                            ),
                          ),
                        ],
                      ),
                    )
                  else
                    SizedBox(
                      height: 30,
                      child: FilledButton(
                        onPressed: outOfStock || busy ? null : onAddToCart,
                        style: FilledButton.styleFrom(
                          backgroundColor: SouqColors.brandPrimary,
                          minimumSize: const Size(0, 32),
                          tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                          padding: const EdgeInsets.symmetric(horizontal: 10),
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(999),
                          ),
                        ),
                        child: busy
                            ? const SizedBox(
                                width: 14,
                                height: 14,
                                child: CircularProgressIndicator(
                                  strokeWidth: 2,
                                  color: Colors.white,
                                ),
                              )
                            : Text(
                                outOfStock
                                    ? t.pick('View', 'عرض')
                                    : t.pick('+ Bag', '+ السلة'),
                                maxLines: 1,
                                softWrap: false,
                                style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.w700),
                              ),
                      ),
                    ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}
