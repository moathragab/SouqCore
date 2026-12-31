import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/foundation.dart' show kIsWeb;
import 'package:material_ui/material_ui.dart';
import 'core/app_state.dart';
import 'core/theme.dart';
import 'screens/account_screen.dart';
import 'screens/cart_checkout_screen.dart';
import 'screens/orders_screen.dart';
import 'screens/storefront_screen.dart';
import 'widgets/souq_widgets.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  // Strictly bound raster/decoded image memory footprint on low-end & mobile devices.
  PaintingBinding.instance.imageCache.maximumSize = 60;
  PaintingBinding.instance.imageCache.maximumSizeBytes = 32 << 20;
  runApp(const SouqCoreApp());
}

class SouqCoreApp extends StatefulWidget {
  final SouqAppState? initialState;

  const SouqCoreApp({super.key, this.initialState});

  @override
  State<SouqCoreApp> createState() => _SouqCoreAppState();
}

class _SouqCoreAppState extends State<SouqCoreApp> {
  late final SouqAppState _state;
  late final bool _ownsState;

  @override
  void initState() {
    super.initState();
    _ownsState = widget.initialState == null;
    _state = widget.initialState ?? SouqAppState();
    if (_ownsState) {
      unawaited(_state.bootstrap());
    }
  }

  @override
  void dispose() {
    if (_ownsState) {
      _state.dispose();
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: _state,
      builder: (context, _) {
        return MaterialApp(
          debugShowCheckedModeBanner: false,
          title: 'SouqCore',
          theme: buildSouqCoreTheme(),
          builder: (context, child) => WebMobileViewportFrame(
            child: Directionality(
              textDirection: _state.isArabic ? TextDirection.rtl : TextDirection.ltr,
              child: child ?? const SizedBox.shrink(),
            ),
          ),
          home: SouqShell(state: _state),
        );
      },
    );
  }
}

/// Keeps Flutter Web anchored to a centered phone-sized viewport instead of stretching across desktop monitors.
class WebMobileViewportFrame extends StatelessWidget {
  static const double maxPhoneWidth = 430.0;
  static const double maxPhoneHeight = 900.0;

  final Widget child;
  final bool forceDesktopFrame;

  const WebMobileViewportFrame({
    super.key,
    required this.child,
    this.forceDesktopFrame = false,
  });

  @override
  Widget build(BuildContext context) {
    final mq = MediaQuery.of(context);
    if (!(kIsWeb || forceDesktopFrame) || mq.size.width <= maxPhoneWidth) {
      return child;
    }

    final useBezelMargin = mq.size.height >= 780;
    final frameHeight = useBezelMargin
        ? math.min(mq.size.height - 28, maxPhoneHeight)
        : mq.size.height;
    final radius = useBezelMargin ? 30.0 : 0.0;

    return ColoredBox(
      color: SouqColors.bgSurfaceAlt,
      child: Center(
        child: Container(
          width: maxPhoneWidth,
          height: frameHeight,
          decoration: BoxDecoration(
            color: SouqColors.bgCanvas,
            borderRadius: BorderRadius.circular(radius),
            border: Border.all(color: SouqColors.borderStrong, width: 1),
            boxShadow: const [
              BoxShadow(
                color: Color(0x22171513),
                blurRadius: 32,
                offset: Offset(0, 14),
              ),
            ],
          ),
          child: ClipRRect(
            borderRadius: BorderRadius.circular(radius),
            child: MediaQuery(
              data: mq.copyWith(size: Size(maxPhoneWidth, frameHeight)),
              child: child,
            ),
          ),
        ),
      ),
    );
  }
}

class SouqShell extends StatefulWidget {
  final SouqAppState state;
  const SouqShell({super.key, required this.state});

  @override
  State<SouqShell> createState() => _SouqShellState();
}

class _SouqShellState extends State<SouqShell> {
  int _lastToastNonce = 0;

  @override
  void initState() {
    super.initState();
    widget.state.addListener(_onStateChanged);
  }

  @override
  void dispose() {
    widget.state.removeListener(_onStateChanged);
    super.dispose();
  }

  void _onStateChanged() {
    final pending = widget.state.pendingLiveToast;
    if (pending == null || pending.nonce == _lastToastNonce) return;
    _lastToastNonce = pending.nonce;
    widget.state.consumeLiveToast();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      final tone = switch (pending.tone) {
        'success' => SouqToastTone.success,
        'warning' => SouqToastTone.warning,
        _ => SouqToastTone.info,
      };
      showSouqToast(context, pending.message, tone: tone);
    });
  }

  List<_NavSpec> _tabs() {
    final state = widget.state;
    final t = state.t;
    return [
      _NavSpec(
        label: t.pick('Shop', 'المتجر'),
        icon: Icons.storefront_outlined,
        selectedIcon: Icons.storefront_rounded,
        builder: () => StorefrontScreen(
          state: state,
          onRequireAuth: () => state.switchTab(3),
        ),
      ),
      _NavSpec(
        label: t.pick('Bag', 'السلة'),
        icon: Icons.shopping_bag_outlined,
        selectedIcon: Icons.shopping_bag_rounded,
        badgeCount: state.cart.totalItemCount,
        builder: () => CartCheckoutScreen(
          state: state,
          onRequireAuth: () => state.switchTab(3),
          onOrderCompleted: () => state.switchTab(2),
        ),
      ),
      _NavSpec(
        label: t.pick('My Orders', 'طلباتي'),
        icon: Icons.receipt_long_outlined,
        selectedIcon: Icons.receipt_long_rounded,
        builder: () => OrdersScreen(
          state: state,
          onRequireAuth: () => state.switchTab(3),
        ),
      ),
      _NavSpec(
        label: t.pick('Account', 'حسابي'),
        icon: Icons.person_outline_rounded,
        selectedIcon: Icons.person_rounded,
        builder: () => AccountScreen(state: state),
      ),
    ];
  }

  @override
  Widget build(BuildContext context) {
    final state = widget.state;
    final t = state.t;
    final tabs = _tabs();
    final safeIndex = state.activeTabIndex.clamp(0, tabs.length - 1);

    return Scaffold(
      appBar: AppBar(
        titleSpacing: 14,
        title: SouqBrandMark(compact: true, isArabic: state.isArabic),
        actions: [
          TextButton(
            style: TextButton.styleFrom(
              minimumSize: const Size(44, 36),
              padding: const EdgeInsets.symmetric(horizontal: 8),
              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
            ),
            onPressed: () => state.setLanguage(!state.isArabic),
            child: Text(
              state.isArabic ? 'EN' : 'عربي',
              style: const TextStyle(
                fontWeight: FontWeight.w800,
                color: SouqColors.brandPrimary,
              ),
            ),
          ),
          IconButton(
            tooltip: t.pick('Notifications', 'الإشعارات'),
            onPressed: () {
              if (!state.isAuthenticated) {
                state.switchTab(tabs.length - 1);
                return;
              }
              NotificationsBottomSheet.show(context, state);
            },
            icon: Badge(
              isLabelVisible: state.unreadNotifications > 0,
              label: Text('${state.unreadNotifications}'),
              backgroundColor: SouqColors.accentTerracotta,
              child: const Icon(Icons.notifications_none_rounded),
            ),
          ),
          const SizedBox(width: 4),
        ],
      ),
      body: state.isBootstrapping
          ? const Center(child: CircularProgressIndicator())
          : tabs[safeIndex].builder(),
      bottomNavigationBar: NavigationBar(
        height: 68,
        labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
        selectedIndex: safeIndex,
        onDestinationSelected: state.switchTab,
        destinations: tabs
            .map(
              (tab) => NavigationDestination(
                icon: tab.badgeCount > 0
                    ? Badge(
                        label: Text('${tab.badgeCount}'),
                        backgroundColor: SouqColors.accentTerracotta,
                        child: Icon(tab.icon),
                      )
                    : Icon(tab.icon),
                selectedIcon: tab.badgeCount > 0
                    ? Badge(
                        label: Text('${tab.badgeCount}'),
                        backgroundColor: SouqColors.accentTerracotta,
                        child: Icon(tab.selectedIcon),
                      )
                    : Icon(tab.selectedIcon),
                label: tab.label,
              ),
            )
            .toList(),
      ),
    );
  }
}

class _NavSpec {
  final String label;
  final IconData icon;
  final IconData selectedIcon;
  final int badgeCount;
  final Widget Function() builder;

  const _NavSpec({
    required this.label,
    required this.icon,
    required this.selectedIcon,
    this.badgeCount = 0,
    required this.builder,
  });
}
