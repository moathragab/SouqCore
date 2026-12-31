import 'package:material_ui/material_ui.dart';
import '../core/api_client.dart';
import '../core/app_state.dart';
import '../core/models.dart';
import '../core/theme.dart';
import '../widgets/souq_widgets.dart';
import 'auth_screen.dart';
import 'product_detail_screen.dart';

class AccountScreen extends StatefulWidget {
  final SouqAppState state;
  const AccountScreen({super.key, required this.state});

  @override
  State<AccountScreen> createState() => _AccountScreenState();
}

class _AccountScreenState extends State<AccountScreen> {
  int _sectionIndex = 0;
  AccountSettings? _settings;
  List<ProductSummary> _wishlist = const [];
  bool _loading = false;
  bool _savingProfile = false;
  bool _updatingPassword = false;

  final _nameCtrl = TextEditingController();
  final _phoneCtrl = TextEditingController();
  String _preferredLang = 'en';
  bool _notifyOrder = true;
  bool _notifyPromo = false;

  final _currPassCtrl = TextEditingController();
  final _newPassCtrl = TextEditingController();
  bool _obscureCurrPass = true;
  bool _obscureNewPass = true;

  @override
  void initState() {
    super.initState();
    widget.state.addListener(_onStateChanged);
    if (widget.state.isAuthenticated) {
      _loadAccount();
    }
  }

  @override
  void dispose() {
    widget.state.removeListener(_onStateChanged);
    _nameCtrl.dispose();
    _phoneCtrl.dispose();
    _currPassCtrl.dispose();
    _newPassCtrl.dispose();
    super.dispose();
  }

  void _onStateChanged() {
    if (widget.state.isAuthenticated && _settings == null && !_loading) {
      _loadAccount();
    } else if (!widget.state.isAuthenticated && _settings != null) {
      setState(() {
        _settings = null;
        _wishlist = const [];
      });
    }
  }

  Future<void> _loadAccount() async {
    setState(() => _loading = true);
    try {
      final settings = await widget.state.api.fetchAccountSettings();
      List<ProductSummary> wishlist = const [];
      if (widget.state.isCustomer) {
        wishlist = await widget.state.api.fetchWishlist();
      }
      if (!mounted) return;
      _nameCtrl.text = settings.fullName;
      _phoneCtrl.text = settings.phoneNumber ?? '';
      _preferredLang = settings.preferredLanguage;
      _notifyOrder = settings.notifyOrderUpdates;
      _notifyPromo = settings.notifyPromotions;
      setState(() {
        _settings = settings;
        _wishlist = wishlist;
        _loading = false;
      });
    } catch (_) {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _saveProfile() async {
    final t = widget.state.t;
    if (_nameCtrl.text.trim().isEmpty) {
      showSouqToast(
        context,
        t.pick('Full name is required.', 'الاسم الكامل مطلوب.'),
        tone: SouqToastTone.warning,
      );
      return;
    }
    setState(() => _savingProfile = true);
    try {
      final updated = await widget.state.api.updateAccountSettings(
        fullName: _nameCtrl.text.trim(),
        phoneNumber: _phoneCtrl.text.trim().isEmpty ? null : _phoneCtrl.text.trim(),
        preferredLanguage: _preferredLang,
        notifyOrderUpdates: _notifyOrder,
        notifyPromotions: _notifyPromo,
      );
      widget.state.updateUserName(updated.fullName);
      await widget.state.setLanguage(_preferredLang == 'ar');
      if (!mounted) return;
      setState(() {
        _settings = updated;
        _savingProfile = false;
      });
      showSouqToast(
        context,
        t.pick('Preferences saved.', 'تم حفظ إعدادات الحساب بنجاح.'),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _savingProfile = false);
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    }
  }

  Future<void> _changePassword() async {
    final t = widget.state.t;
    final hasPassword = _settings?.hasPassword ?? true;
    if ((hasPassword && _currPassCtrl.text.isEmpty) || _newPassCtrl.text.length < 8) {
      showSouqToast(
        context,
        hasPassword
            ? t.pick(
                'Enter current password and a new password (8+ chars).',
                'أدخل كلمة المرور الحالية وكلمة مرور جديدة لا تقل عن 8 أحرف.',
              )
            : t.pick(
                'Enter a new password with at least 8 characters.',
                'أدخل كلمة مرور جديدة لا تقل عن 8 أحرف.',
              ),
        tone: SouqToastTone.warning,
      );
      return;
    }
    final nextPwd = _newPassCtrl.text;
    final email = widget.state.user?.email ?? '';
    setState(() => _updatingPassword = true);
    try {
      await widget.state.api.changePassword(
        currentPassword: hasPassword ? _currPassCtrl.text : '',
        newPassword: nextPwd,
      );
      if (email.isNotEmpty) {
        try {
          final freshSession = await widget.state.api.login(email, nextPwd);
          await widget.state.applyAuthSession(freshSession);
        } catch (_) {}
      }
      if (!mounted) return;
      _currPassCtrl.clear();
      _newPassCtrl.clear();
      setState(() => _updatingPassword = false);
      showSouqToast(
        context,
        t.pick('Password updated.', 'تم تحديث كلمة المرور بنجاح.'),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _updatingPassword = false);
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    }
  }

  Future<void> _openAddressDialog({CustomerAddress? existing}) async {
    final t = widget.state.t;
    final labelCtrl = TextEditingController(text: existing?.label ?? t.pick('Home', 'المنزل'));
    final recipientCtrl = TextEditingController(
      text: existing?.recipientName ?? widget.state.user?.fullName ?? '',
    );
    final phoneCtrl = TextEditingController(text: existing?.phone ?? '');
    final cityCtrl = TextEditingController(text: existing?.city ?? t.pick('Cairo', 'القاهرة'));
    final streetCtrl = TextEditingController(text: existing?.streetAddress ?? '');
    final postalCtrl = TextEditingController(text: existing?.postalCode ?? '');
    bool isDefault = existing?.isDefault ?? (_settings?.addresses.isEmpty ?? true);

    final saved = await showDialog<bool>(
      context: context,
      builder: (_) => StatefulBuilder(
        builder: (context, setModalState) => Directionality(
          textDirection: widget.state.isArabic ? TextDirection.rtl : TextDirection.ltr,
          child: AlertDialog(
            title: Text(
              existing == null
                  ? t.pick('Add Shipping Address', 'إضافة عنوان شحن')
                  : t.pick('Edit Address', 'تعديل العنوان'),
            ),
            content: SingleChildScrollView(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  TextField(
                    controller: labelCtrl,
                    decoration: InputDecoration(labelText: t.pick('Label (e.g. Home)', 'التسمية (مثل: المنزل)')),
                  ),
                  const SizedBox(height: 8),
                  TextField(
                    controller: recipientCtrl,
                    decoration: InputDecoration(labelText: t.pick('Recipient', 'المستلم')),
                  ),
                  const SizedBox(height: 8),
                  TextField(
                    controller: phoneCtrl,
                    keyboardType: TextInputType.phone,
                    decoration: InputDecoration(labelText: t.pick('Phone', 'رقم الهاتف')),
                  ),
                  const SizedBox(height: 8),
                  TextField(
                    controller: cityCtrl,
                    decoration: InputDecoration(labelText: t.pick('City', 'المدينة')),
                  ),
                  const SizedBox(height: 8),
                  TextField(
                    controller: streetCtrl,
                    decoration: InputDecoration(labelText: t.pick('Street Address', 'العنوان التفصيلي')),
                  ),
                  const SizedBox(height: 8),
                  TextField(
                    controller: postalCtrl,
                    decoration: InputDecoration(labelText: t.pick('Postal Code (Optional)', 'الرمز البريدي (اختياري)')),
                  ),
                  CheckboxListTile(
                    contentPadding: EdgeInsets.zero,
                    value: isDefault,
                    title: Text(t.pick('Set as default address', 'تعيين كعنوان افتراضي')),
                    onChanged: (v) => setModalState(() => isDefault = v ?? false),
                  ),
                ],
              ),
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.of(context).pop(false),
                child: Text(t.pick('Cancel', 'إلغاء')),
              ),
              ElevatedButton(
                onPressed: () => Navigator.of(context).pop(true),
                child: Text(t.pick('Save', 'حفظ')),
              ),
            ],
          ),
        ),
      ),
    );

    if (saved == true) {
      try {
        final cleanPostal = postalCtrl.text.trim();
        await widget.state.api.saveAddress(
          id: existing?.id,
          label: labelCtrl.text.trim(),
          recipientName: recipientCtrl.text.trim(),
          phone: phoneCtrl.text.trim(),
          city: cityCtrl.text.trim(),
          streetAddress: streetCtrl.text.trim(),
          postalCode: cleanPostal.isEmpty ? null : cleanPostal,
          isDefault: isDefault,
        );
        await _loadAccount();
        if (!mounted) return;
        showSouqToast(
          context,
          t.pick('Address saved.', 'تم حفظ العنوان بنجاح.'),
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
    labelCtrl.dispose();
    recipientCtrl.dispose();
    phoneCtrl.dispose();
    cityCtrl.dispose();
    streetCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.state,
      builder: (context, _) {
        if (!widget.state.isAuthenticated) {
          return AuthScreen(state: widget.state);
        }

        final t = widget.state.t;
        final user = widget.state.user!;
        final initial = user.fullName.isNotEmpty ? user.fullName[0].toUpperCase() : 'S';

        return RefreshIndicator(
          color: SouqColors.brandPrimary,
          onRefresh: _loadAccount,
          child: ListView(
            padding: const EdgeInsets.all(16),
            children: [
              Container(
                padding: const EdgeInsets.all(16),
                decoration: BoxDecoration(
                  borderRadius: BorderRadius.circular(18),
                  border: Border.all(color: SouqColors.borderSubtle),
                  gradient: const LinearGradient(
                    colors: [Color(0xFFEFEAE0), Color(0xFFF7F5F0), Color(0xFFE9EFE9)],
                    begin: Alignment.topLeft,
                    end: Alignment.bottomRight,
                  ),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Container(
                          width: 48,
                          height: 48,
                          decoration: BoxDecoration(
                            color: SouqColors.brandPrimary,
                            shape: BoxShape.circle,
                            border: Border.all(color: Colors.white, width: 2),
                          ),
                          alignment: Alignment.center,
                          child: Text(
                            initial,
                            style: const TextStyle(
                              color: Colors.white,
                              fontWeight: FontWeight.w800,
                              fontSize: 19,
                            ),
                          ),
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                user.fullName,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: const TextStyle(
                                  fontWeight: FontWeight.w800,
                                  fontSize: 17,
                                  color: SouqColors.inkPrimary,
                                ),
                              ),
                              const SizedBox(height: 2),
                              Text(
                                user.email,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: const TextStyle(
                                  color: SouqColors.inkSecondary,
                                  fontSize: 12.5,
                                ),
                              ),
                            ],
                          ),
                        ),
                        const SizedBox(width: 8),
                        SouqBadge(
                          label: t.pick('Shopper', 'حساب مشتري'),
                          tone: SouqBadgeTone.green,
                        ),
                      ],
                    ),
                    const SizedBox(height: 14),
                    Row(
                      children: [
                        Expanded(
                          child: InkWell(
                            borderRadius: BorderRadius.circular(14),
                            onTap: () => widget.state.switchTab(1),
                            child: SouqKpiTile(
                              label: t.pick('In Bag', 'في السلة'),
                              value: '${widget.state.cart.totalItemCount}',
                              accentColor: SouqColors.brandPrimary,
                            ),
                          ),
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: InkWell(
                            borderRadius: BorderRadius.circular(14),
                            onTap: () => setState(() => _sectionIndex = 2),
                            child: SouqKpiTile(
                              label: t.pick('Wishlist', 'المفضلة'),
                              value: '${widget.state.wishlistIds.length}',
                              accentColor: SouqColors.accentTerracotta,
                            ),
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 12),
              SizedBox(
                height: 44,
                child: ListView(
                  scrollDirection: Axis.horizontal,
                  children: [
                    ChoiceChip(
                      label: Text(t.pick('Profile', 'الملف الشخصي')),
                      selected: _sectionIndex == 0,
                      onSelected: (_) => setState(() => _sectionIndex = 0),
                    ),
                    const SizedBox(width: 8),
                    ChoiceChip(
                      label: Text(t.pick('Addresses', 'العناوين')),
                      selected: _sectionIndex == 1,
                      onSelected: (_) => setState(() => _sectionIndex = 1),
                    ),
                    const SizedBox(width: 8),
                    ChoiceChip(
                      label: Text(t.pick('Wishlist', 'المفضلة')),
                      selected: _sectionIndex == 2,
                      onSelected: (_) => setState(() => _sectionIndex = 2),
                    ),
                    const SizedBox(width: 8),
                    ChoiceChip(
                      label: Text(t.pick('Security', 'الأمان')),
                      selected: _sectionIndex == 3,
                      onSelected: (_) => setState(() => _sectionIndex = 3),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 12),
              if (_loading && _settings == null)
                const Center(
                  child: Padding(
                    padding: EdgeInsets.all(24),
                    child: CircularProgressIndicator(),
                  ),
                )
              else if (_sectionIndex == 0) ...[
                SouqSectionCard(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Row(
                        children: [
                          const Icon(
                            Icons.person_outline_rounded,
                            size: 18,
                            color: SouqColors.brandPrimary,
                          ),
                          const SizedBox(width: 6),
                          Expanded(
                            child: Text(
                              t.pick('Personal Details', 'البيانات الشخصية'),
                              style: const TextStyle(
                                fontWeight: FontWeight.w800,
                                fontSize: 15,
                                color: SouqColors.inkPrimary,
                              ),
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 12),
                      TextField(
                        controller: _nameCtrl,
                        decoration: InputDecoration(
                          labelText: t.pick('Full Name', 'الاسم الكامل'),
                          prefixIcon: const Icon(Icons.badge_outlined, size: 19),
                        ),
                      ),
                      const SizedBox(height: 10),
                      TextField(
                        controller: _phoneCtrl,
                        keyboardType: TextInputType.phone,
                        decoration: InputDecoration(
                          labelText: t.pick('Phone Number', 'رقم الهاتف'),
                          prefixIcon: const Icon(Icons.phone_outlined, size: 19),
                        ),
                      ),
                      const SizedBox(height: 10),
                      DropdownButtonFormField<String>(
                        initialValue: _preferredLang,
                        isExpanded: true,
                        decoration: InputDecoration(
                          labelText: t.pick('App Language', 'لغة التطبيق'),
                          prefixIcon: const Icon(Icons.language_rounded, size: 19),
                        ),
                        items: const [
                          DropdownMenuItem(value: 'en', child: Text('English (LTR)')),
                          DropdownMenuItem(value: 'ar', child: Text('العربية (RTL)')),
                        ],
                        onChanged: (v) {
                          if (v != null) setState(() => _preferredLang = v);
                        },
                      ),
                      const Divider(height: 24, color: SouqColors.borderSubtle),
                      Row(
                        children: [
                          const Icon(
                            Icons.notifications_none_rounded,
                            size: 18,
                            color: SouqColors.brandPrimary,
                          ),
                          const SizedBox(width: 6),
                          Expanded(
                            child: Text(
                              t.pick('Notifications', 'تفضيلات الإشعارات'),
                              style: const TextStyle(
                                fontWeight: FontWeight.w800,
                                fontSize: 15,
                                color: SouqColors.inkPrimary,
                              ),
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 4),
                      SwitchListTile(
                        contentPadding: EdgeInsets.zero,
                        value: _notifyOrder,
                        title: Text(
                          t.pick('Order & delivery updates', 'تحديثات الطلبات والشحن'),
                          style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w600),
                        ),
                        subtitle: Text(
                          t.pick('Shipping tracking and payment alerts', 'تنبيهات الشحن وحالة الدفع'),
                          style: const TextStyle(fontSize: 11.5, color: SouqColors.inkMuted),
                        ),
                        onChanged: (v) => setState(() => _notifyOrder = v),
                      ),
                      SwitchListTile(
                        contentPadding: EdgeInsets.zero,
                        value: _notifyPromo,
                        title: Text(
                          t.pick('New drops & promo offers', 'أحدث المنتجات والعروض'),
                          style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w600),
                        ),
                        subtitle: Text(
                          t.pick('Seasonal studio releases and discounts', 'إصدارات المتاجر وأكواد الخصم'),
                          style: const TextStyle(fontSize: 11.5, color: SouqColors.inkMuted),
                        ),
                        onChanged: (v) => setState(() => _notifyPromo = v),
                      ),
                      const SizedBox(height: 12),
                      ElevatedButton.icon(
                        onPressed: _savingProfile ? null : _saveProfile,
                        icon: _savingProfile
                            ? const SizedBox(
                                width: 16,
                                height: 16,
                                child: CircularProgressIndicator(
                                  strokeWidth: 2,
                                  color: Colors.white,
                                ),
                              )
                            : const Icon(Icons.check_rounded, size: 18),
                        label: Text(t.pick('Save Preferences', 'حفظ الإعدادات')),
                      ),
                    ],
                  ),
                ),
              ] else if (_sectionIndex == 1) ...[
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        t.pick('Saved Addresses', 'عناوين الشحن المحفوظة'),
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
                      ),
                    ),
                    const SizedBox(width: 8),
                    ElevatedButton.icon(
                      onPressed: () => _openAddressDialog(),
                      icon: const Icon(Icons.add_rounded, size: 18),
                      label: Text(t.pick('Add', 'إضافة')),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                if ((_settings?.addresses ?? const []).isEmpty)
                  SouqSectionCard(
                    child: Text(
                      t.pick('No saved addresses yet.', 'لا توجد عناوين محفوظة بعد.'),
                      style: const TextStyle(color: SouqColors.inkSecondary),
                    ),
                  )
                else
                  ..._settings!.addresses.map(
                    (addr) => Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: SouqSectionCard(
                        padding: const EdgeInsets.all(14),
                        child: Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Wrap(
                                    spacing: 8,
                                    runSpacing: 4,
                                    crossAxisAlignment: WrapCrossAlignment.center,
                                    children: [
                                      Text(
                                        addr.label,
                                        style: const TextStyle(fontWeight: FontWeight.w800),
                                      ),
                                      if (addr.isDefault)
                                        SouqBadge(
                                          label: t.pick('Default', 'افتراضي'),
                                          tone: SouqBadgeTone.green,
                                        ),
                                    ],
                                  ),
                                  const SizedBox(height: 6),
                                  Text(
                                    '${addr.recipientName} · ${addr.phone}',
                                    style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w600),
                                  ),
                                  const SizedBox(height: 2),
                                  Text(
                                    '${addr.city} — ${addr.streetAddress}',
                                    style: const TextStyle(
                                      color: SouqColors.inkSecondary,
                                      fontSize: 12.5,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                            IconButton(
                              visualDensity: VisualDensity.compact,
                              constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                              padding: EdgeInsets.zero,
                              icon: const Icon(Icons.edit_outlined, size: 20),
                              onPressed: () => _openAddressDialog(existing: addr),
                            ),
                            IconButton(
                              visualDensity: VisualDensity.compact,
                              constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                              padding: EdgeInsets.zero,
                              icon: const Icon(Icons.delete_outline, size: 20, color: SouqColors.statusDanger),
                              onPressed: () async {
                                await widget.state.api.deleteAddress(addr.id);
                                await _loadAccount();
                                if (!context.mounted) return;
                                showSouqToast(
                                  context,
                                  t.pick('Address removed.', 'تم حذف العنوان.'),
                                  tone: SouqToastTone.info,
                                );
                              },
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
              ] else if (_sectionIndex == 2) ...[
                if (_wishlist.isEmpty)
                  SouqSectionCard(
                    child: Text(
                      t.pick('No saved items in your wishlist.', 'لا توجد منتجات في المفضلة حالياً.'),
                      style: const TextStyle(color: SouqColors.inkSecondary),
                    ),
                  )
                else
                  ..._wishlist.map(
                    (p) => Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: SouqSectionCard(
                        padding: const EdgeInsets.all(12),
                        child: Row(
                          children: [
                            SouqCachedImage(
                              resolvedUrl: widget.state.api.resolveImageUrl(p.imageUrl),
                              cacheWidth: 220,
                              width: 56,
                              height: 56,
                              borderRadius: BorderRadius.circular(10),
                              fallbackLabel: p.sku,
                            ),
                            const SizedBox(width: 12),
                            Expanded(
                              child: InkWell(
                                onTap: () => Navigator.of(context).push(
                                  MaterialPageRoute<void>(
                                    builder: (_) => ProductDetailScreen(
                                      state: widget.state,
                                      productId: p.id,
                                      onRequireAuth: () {},
                                    ),
                                  ),
                                ),
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      t.pick(p.nameEn, p.nameAr),
                                      maxLines: 2,
                                      overflow: TextOverflow.ellipsis,
                                      style: const TextStyle(fontWeight: FontWeight.w700),
                                    ),
                                    const SizedBox(height: 2),
                                    Text(
                                      t.formatUsd(p.price),
                                      style: const TextStyle(
                                        color: SouqColors.brandPrimary,
                                        fontWeight: FontWeight.w800,
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            ),
                            IconButton(
                              visualDensity: VisualDensity.compact,
                              constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                              padding: EdgeInsets.zero,
                              tooltip: t.pick('Add to bag', 'أضف للسلة'),
                              icon: const Icon(
                                Icons.add_shopping_cart_rounded,
                                size: 20,
                                color: SouqColors.brandPrimary,
                              ),
                              onPressed: p.availableQuantity <= 0
                                  ? null
                                  : () async {
                                      await widget.state.addToCart(p.id, quantity: 1);
                                      if (!context.mounted) return;
                                      showSouqToast(
                                        context,
                                        t.pick('Moved to your bag.', 'تمت الإضافة إلى السلة.'),
                                      );
                                    },
                            ),
                            IconButton(
                              visualDensity: VisualDensity.compact,
                              constraints: const BoxConstraints.tightFor(width: 34, height: 34),
                              padding: EdgeInsets.zero,
                              icon: const Icon(Icons.favorite_rounded, color: SouqColors.accentTerracotta),
                              onPressed: () async {
                                await widget.state.toggleWishlist(p.id);
                                await _loadAccount();
                              },
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
              ] else ...[
                SouqSectionCard(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Row(
                        children: [
                          const Icon(
                            Icons.lock_outline_rounded,
                            size: 18,
                            color: SouqColors.brandPrimary,
                          ),
                          const SizedBox(width: 6),
                          Expanded(
                            child: Text(
                              t.pick('Account Security', 'أمان الحساب'),
                              style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
                            ),
                          ),
                        ],
                      ),
                      if (_settings?.hasGoogleLinked == true) ...[
                        const SizedBox(height: 10),
                        Align(
                          alignment: AlignmentDirectional.centerStart,
                          child: SouqBadge(
                            label: t.pick('Google Account Linked', 'مرتبط بحساب Google'),
                            tone: SouqBadgeTone.green,
                          ),
                        ),
                      ],
                      if (_settings?.hasPassword ?? true) ...[
                        const SizedBox(height: 12),
                        TextField(
                          controller: _currPassCtrl,
                          obscureText: _obscureCurrPass,
                          decoration: InputDecoration(
                            labelText: t.pick('Current Password', 'كلمة المرور الحالية'),
                            suffixIcon: IconButton(
                              icon: Icon(
                                _obscureCurrPass
                                    ? Icons.visibility_outlined
                                    : Icons.visibility_off_outlined,
                              ),
                              onPressed: () => setState(() => _obscureCurrPass = !_obscureCurrPass),
                            ),
                          ),
                        ),
                      ],
                      const SizedBox(height: 10),
                      TextField(
                        controller: _newPassCtrl,
                        obscureText: _obscureNewPass,
                        decoration: InputDecoration(
                          labelText: t.pick('New Password', 'كلمة المرور الجديدة'),
                          helperText: t.pick(
                            'Use at least 8 characters with letters and numbers.',
                            'استخدم 8 أحرف على الأقل تتضمن حروفاً وأرقاماً.',
                          ),
                          suffixIcon: IconButton(
                            icon: Icon(
                              _obscureNewPass
                                  ? Icons.visibility_outlined
                                  : Icons.visibility_off_outlined,
                            ),
                            onPressed: () => setState(() => _obscureNewPass = !_obscureNewPass),
                          ),
                        ),
                      ),
                      const SizedBox(height: 14),
                      ElevatedButton(
                        onPressed: _updatingPassword ? null : _changePassword,
                        child: Text(
                          _updatingPassword
                              ? t.pick('Updating...', 'جارٍ التحديث...')
                              : t.pick('Update Password', 'تغيير كلمة المرور'),
                        ),
                      ),
                    ],
                  ),
                ),
              ],
              const SizedBox(height: 16),
              SouqSectionCard(
                padding: const EdgeInsets.all(14),
                child: SizedBox(
                  width: double.infinity,
                  child: OutlinedButton.icon(
                    onPressed: widget.state.signOut,
                    style: OutlinedButton.styleFrom(
                      foregroundColor: SouqColors.statusDanger,
                      side: BorderSide(color: SouqColors.statusDanger.withValues(alpha: 0.35)),
                    ),
                    icon: const Icon(Icons.logout_rounded, size: 18),
                    label: Text(t.pick('Sign Out', 'تسجيل الخروج')),
                  ),
                ),
              ),
              const SizedBox(height: 24),
            ],
          ),
        );
      },
    );
  }
}
