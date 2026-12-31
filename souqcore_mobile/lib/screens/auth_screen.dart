import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:google_sign_in/google_sign_in.dart';
import 'package:material_ui/material_ui.dart';
import '../core/api_client.dart';
import '../core/app_state.dart';
import '../core/google_auth.dart';
import '../core/models.dart';
import '../core/theme.dart';
import '../widgets/souq_widgets.dart';

class AuthScreen extends StatefulWidget {
  final SouqAppState state;
  const AuthScreen({super.key, required this.state});

  @override
  State<AuthScreen> createState() => _AuthScreenState();
}

class _AuthScreenState extends State<AuthScreen> {
  final _emailCtrl = TextEditingController();
  final _passwordCtrl = TextEditingController();
  final _fullNameCtrl = TextEditingController();

  bool _isRegister = false;
  bool _obscurePassword = true;
  bool _loading = false;
  List<DemoAccount> _demoCustomers = const [];
  StreamSubscription<GoogleSignInAuthenticationEvent>? _gsiSub;
  bool _gsiReady = false;

  @override
  void initState() {
    super.initState();
    _initAuthOptions();
  }

  @override
  void dispose() {
    _gsiSub?.cancel();
    _emailCtrl.dispose();
    _passwordCtrl.dispose();
    _fullNameCtrl.dispose();
    super.dispose();
  }

  String _effectiveGoogleClientId() {
    final cfg = widget.state.config;
    final webId = cfg.googleClientId?.trim() ?? '';
    final androidId = cfg.googleAndroidClientId?.trim() ?? '';
    if (kIsWeb) return webId;
    return webId.isNotEmpty ? webId : androidId;
  }

  Future<void> _initAuthOptions() async {
    if (widget.state.config.demoAuthEnabled) {
      try {
        final list = await widget.state.api.fetchDemoAccounts();
        if (mounted) {
          setState(() {
            _demoCustomers = list.where((a) => a.role == 'Customer').toList();
          });
        }
      } catch (_) {}
    }

    final googleClientId = _effectiveGoogleClientId();
    if (googleClientId.isNotEmpty) {
      try {
        await GoogleAuthService.ensureInitialized(googleClientId);
        _gsiSub = GoogleAuthService.authenticationEvents.listen((event) {
          if (event is GoogleSignInAuthenticationEventSignIn) {
            final idToken = event.user.authentication.idToken;
            if (idToken != null && idToken.isNotEmpty && mounted) {
              unawaited(_completeGoogleLogin(idToken));
            }
          }
        });
        if (mounted) setState(() => _gsiReady = true);
      } catch (_) {}
    }
  }

  Future<void> _completeGoogleLogin(String idToken) async {
    if (_loading) return;
    setState(() => _loading = true);
    try {
      final session = await widget.state.api.loginWithGoogle(idToken);
      await widget.state.applyAuthSession(session);
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _handleNativeGoogle() async {
    final t = widget.state.t;
    final googleClientId = _effectiveGoogleClientId();
    if (googleClientId.isEmpty) return;
    setState(() => _loading = true);
    try {
      final idToken = await GoogleAuthService.signInAndGetIdToken(googleClientId);
      if (idToken != null && idToken.isNotEmpty) {
        final session = await widget.state.api.loginWithGoogle(idToken);
        await widget.state.applyAuthSession(session);
      }
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } on GoogleSignInException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        t.pick(
          'Google Sign-In failed (${e.code.name}): ${e.description ?? ''}',
          'فشل تسجيل الدخول عبر Google (${e.code.name}). تأكد من حساب الاختبار وبصمة التطبيق.',
        ),
        tone: SouqToastTone.error,
      );
    } catch (e) {
      if (!mounted) return;
      showSouqToast(context, '$e', tone: SouqToastTone.error);
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _submit() async {
    final t = widget.state.t;
    final email = _emailCtrl.text.trim();
    final password = _passwordCtrl.text;
    if (email.isEmpty || password.isEmpty) {
      showSouqToast(
        context,
        t.pick('Email and password are required.', 'البريد الإلكتروني وكلمة المرور مطلوبان.'),
        tone: SouqToastTone.warning,
      );
      return;
    }

    final isRegister = _isRegister && widget.state.config.registrationOpen;
    setState(() => _loading = true);
    try {
      late AuthSession session;
      if (!isRegister) {
        session = await widget.state.api.login(email, password);
      } else {
        session = await widget.state.api.registerCustomer(
          email: email,
          fullName: _fullNameCtrl.text.trim(),
          password: password,
        );
      }
      await widget.state.applyAuthSession(session);
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _runCustomerDemo({String? email}) async {
    setState(() => _loading = true);
    try {
      final session = await widget.state.api.demoLogin(role: 'Customer', email: email);
      await widget.state.applyAuthSession(session);
    } on ApiException catch (e) {
      if (!mounted) return;
      showSouqToast(
        context,
        widget.state.t.resolveError(e.code, e.message),
        tone: SouqToastTone.error,
      );
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.state,
      builder: (context, _) {
        final t = widget.state.t;
        final cfg = widget.state.config;
        final isRegister = _isRegister && cfg.registrationOpen;
        final hasGoogle = _effectiveGoogleClientId().isNotEmpty && _gsiReady;

        return ListView(
          padding: const EdgeInsets.all(16),
          children: [
            SouqSectionCard(
              padding: const EdgeInsets.all(18),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Wrap(
                    alignment: WrapAlignment.spaceBetween,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    spacing: 8,
                    runSpacing: 6,
                    children: [
                      SouqBrandMark(compact: true, isArabic: widget.state.isArabic),
                      if (cfg.registrationOpen)
                        TextButton(
                          style: TextButton.styleFrom(
                            padding: const EdgeInsets.symmetric(horizontal: 8),
                            tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                          ),
                          onPressed: () => setState(() => _isRegister = !_isRegister),
                          child: Text(
                            isRegister
                                ? t.pick('Have an account? Sign In', 'لديك حساب؟ دخول')
                                : t.pick('Create Account', 'إنشاء حساب'),
                          ),
                        ),
                    ],
                  ),
                  const SizedBox(height: 14),
                  Text(
                    isRegister
                        ? t.pick('Create Shopper Account', 'إنشاء حساب مشتري')
                        : t.pick('Sign In to Shop', 'تسجيل الدخول للتسوق'),
                    style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w800),
                  ),
                  const SizedBox(height: 6),
                  Text(
                    t.pick(
                      'Mobile app is dedicated to shoppers (Customer accounts). Vendor and Admin portals run on SouqCore Web.',
                      'تطبيق الجوال مخصص للمتسوقين (حسابات العملاء فقط). بوابة التاجر ولوحة الإدارة متاحة عبر موقع الويب.',
                    ),
                    style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12),
                  ),
                  if (cfg.maintenanceModeEnabled) ...[
                    const SizedBox(height: 8),
                    SouqBadge(
                      label: t.pick('Maintenance mode active — new signups paused', 'وضع الصيانة نشط — التسجيل الجديد متوقف مؤقتاً'),
                      tone: SouqBadgeTone.warning,
                    ),
                  ] else if (!cfg.registrationOpen) ...[
                    const SizedBox(height: 8),
                    SouqBadge(
                      label: t.pick('New signups temporarily paused', 'التسجيل الجديد متوقف مؤقتاً'),
                      tone: SouqBadgeTone.warning,
                    ),
                  ],
                  const SizedBox(height: 16),
                  if (isRegister) ...[
                    TextField(
                      controller: _fullNameCtrl,
                      decoration: InputDecoration(labelText: t.pick('Full Name', 'الاسم الكامل')),
                    ),
                    const SizedBox(height: 12),
                  ],
                  TextField(
                    controller: _emailCtrl,
                    keyboardType: TextInputType.emailAddress,
                    decoration: InputDecoration(labelText: t.pick('Email', 'البريد الإلكتروني')),
                  ),
                  const SizedBox(height: 12),
                  TextField(
                    controller: _passwordCtrl,
                    obscureText: _obscurePassword,
                    decoration: InputDecoration(
                      labelText: t.pick('Password', 'كلمة المرور'),
                      suffixIcon: IconButton(
                        icon: Icon(
                          _obscurePassword ? Icons.visibility_outlined : Icons.visibility_off_outlined,
                        ),
                        onPressed: () => setState(() => _obscurePassword = !_obscurePassword),
                      ),
                    ),
                  ),
                  const SizedBox(height: 18),
                  ElevatedButton(
                    style: ElevatedButton.styleFrom(
                      minimumSize: const Size.fromHeight(48),
                    ),
                    onPressed: _loading ? null : _submit,
                    child: _loading
                        ? const SizedBox(
                            width: 18,
                            height: 18,
                            child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white),
                          )
                        : Text(
                            isRegister
                                ? t.pick('Create Shopper Account', 'إنشاء حساب المشتري')
                                : t.pick('Sign In', 'دخول'),
                          ),
                  ),
                  if (hasGoogle) ...[
                    const SizedBox(height: 14),
                    const Divider(
                      height: 1,
                      thickness: 1,
                      color: SouqColors.borderSubtle,
                    ),
                    const SizedBox(height: 10),
                    if (GoogleAuthService.supportsInteractiveButton)
                      Padding(
                        padding: const EdgeInsets.fromLTRB(14, 2, 14, 8),
                        child: SizedBox(
                          width: double.infinity,
                          height: 46,
                          child: OutlinedButton.icon(
                            onPressed: _loading ? null : _handleNativeGoogle,
                            style: OutlinedButton.styleFrom(
                              minimumSize: const Size.fromHeight(46),
                              shape: const StadiumBorder(),
                              side: const BorderSide(color: SouqColors.borderStrong),
                            ),
                            icon: const Icon(Icons.login_rounded, size: 18),
                            label: Text(t.pick('Continue with Google', 'المتابعة باستخدام Google')),
                          ),
                        ),
                      )
                    else if (kIsWeb)
                      GoogleAuthService.buildWebButton(isArabic: widget.state.isArabic),
                    const SizedBox(height: 8),
                  ],
                ],
              ),
            ),
            if (cfg.demoAuthEnabled) ...[
              const SizedBox(height: 14),
              SouqSectionCard(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    SouqBadge(
                      label: t.pick('QUICK DEMO SHOPPER', 'دخول تجريبي للمشتري'),
                      tone: SouqBadgeTone.terracotta,
                    ),
                    const SizedBox(height: 8),
                    Text(
                      t.pick(
                        'Try browsing, bag, promo codes, and checkout instantly as a demo shopper.',
                        'جرّب التصفح والحقيبة وأكواد الخصم وإتمام الطلب فوراً بحساب مشتري تجريبي.',
                      ),
                      style: const TextStyle(color: SouqColors.inkSecondary, fontSize: 12.5),
                    ),
                    const SizedBox(height: 12),
                    if (_demoCustomers.isEmpty)
                      OutlinedButton.icon(
                        onPressed: _loading ? null : () => _runCustomerDemo(),
                        icon: const Icon(Icons.person_outline_rounded, size: 18),
                        label: Text(t.pick('Enter as Demo Shopper', 'الدخول كمشتري تجريبي')),
                      )
                    else
                      Column(
                        children: _demoCustomers.map((acc) {
                          return Padding(
                            padding: const EdgeInsets.only(bottom: 10),
                            child: Container(
                              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                              decoration: BoxDecoration(
                                color: SouqColors.bgCanvas,
                                borderRadius: BorderRadius.circular(12),
                                border: Border.all(color: SouqColors.borderSubtle),
                              ),
                              child: Row(
                                children: [
                                  Expanded(
                                    child: Column(
                                      crossAxisAlignment: CrossAxisAlignment.start,
                                      children: [
                                        Text(
                                          acc.fullName,
                                          maxLines: 1,
                                          overflow: TextOverflow.ellipsis,
                                          style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 14),
                                        ),
                                        const SizedBox(height: 2),
                                        Text(
                                          '${t.roleLabel(acc.role)} · ${acc.email}',
                                          maxLines: 1,
                                          overflow: TextOverflow.ellipsis,
                                          style: const TextStyle(fontSize: 11.5, color: SouqColors.inkSecondary),
                                        ),
                                      ],
                                    ),
                                  ),
                                  const SizedBox(width: 10),
                                  FilledButton(
                                    style: FilledButton.styleFrom(
                                      minimumSize: const Size(68, 38),
                                      padding: const EdgeInsets.symmetric(horizontal: 14),
                                    ),
                                    onPressed: _loading ? null : () => _runCustomerDemo(email: acc.email),
                                    child: Text(t.pick('Enter', 'دخول')),
                                  ),
                                ],
                              ),
                            ),
                          );
                        }).toList(),
                      ),
                  ],
                ),
              ),
            ],
            const SizedBox(height: 24),
          ],
        );
      },
    );
  }
}
