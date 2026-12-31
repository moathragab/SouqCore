import 'package:flutter/foundation.dart' show kIsWeb;
import 'package:material_ui/material_ui.dart';
import '../core/app_state.dart';
import '../core/models.dart';
import '../core/theme.dart';

/// Vector emblem matching SouqCore web navbar SVG (forest bag + terracotta diamond).
class SouqLogoEmblem extends StatelessWidget {
  final double size;

  const SouqLogoEmblem({super.key, this.size = 38});

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: size,
      height: size,
      child: CustomPaint(
        painter: _SouqLogoMarkPainter(),
      ),
    );
  }
}

class _SouqLogoMarkPainter extends CustomPainter {
  @override
  void paint(Canvas canvas, Size size) {
    final sx = size.width / 40.0;
    final sy = size.height / 40.0;
    canvas.save();
    canvas.scale(sx, sy);

    final bgPaint = Paint()..color = SouqColors.brandPrimary;
    canvas.drawRRect(
      RRect.fromRectAndRadius(const Rect.fromLTWH(0, 0, 40, 40), const Radius.circular(11)),
      bgPaint,
    );

    final strokePaint = Paint()
      ..color = SouqColors.bgCanvas
      ..style = PaintingStyle.stroke
      ..strokeWidth = 2.1
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round;

    // Handle arch: M14 15.5V13.5C14 10.4624 16.4624 8 19.5 8H20.5C23.5376 8 26 10.4624 26 13.5V15.5
    final handle = Path()
      ..moveTo(14, 15.5)
      ..lineTo(14, 13.5)
      ..arcToPoint(const Offset(19.5, 8), radius: const Radius.circular(5.5))
      ..lineTo(20.5, 8)
      ..arcToPoint(const Offset(26, 13.5), radius: const Radius.circular(5.5))
      ..lineTo(26, 15.5);
    canvas.drawPath(handle, strokePaint);

    // Bag body: rect x=10.5 y=15.5 width=19 height=16.5 rx=4
    canvas.drawRRect(
      RRect.fromRectAndRadius(const Rect.fromLTWH(10.5, 15.5, 19, 16.5), const Radius.circular(4)),
      strokePaint,
    );

    // Center diamond: (20, 19.5) -> (24, 23.5) -> (20, 27.5) -> (16, 23.5)
    final diamondPaint = Paint()..color = const Color(0xFFC8623B);
    final diamond = Path()
      ..moveTo(20, 19.5)
      ..lineTo(24, 23.5)
      ..lineTo(20, 27.5)
      ..lineTo(16, 23.5)
      ..close();
    canvas.drawPath(diamond, diamondPaint);

    canvas.restore();
  }

  @override
  bool shouldRepaint(covariant CustomPainter oldDelegate) => false;
}

class SouqBrandMark extends StatelessWidget {
  final bool compact;
  final bool isArabic;

  const SouqBrandMark({
    super.key,
    this.compact = false,
    this.isArabic = false,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        SouqLogoEmblem(size: compact ? 34 : 40),
        const SizedBox(width: 10),
        Flexible(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(
                'SouqCore',
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  color: SouqColors.inkPrimary,
                  fontWeight: FontWeight.w800,
                  fontSize: compact ? 15.5 : 17.5,
                  letterSpacing: -0.2,
                  height: 1.15,
                ),
              ),
              if (!compact)
                Text(
                  isArabic ? 'متجر التصميم والحرفية' : 'Design & Craft Marketplace',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(
                    color: SouqColors.inkMuted,
                    fontSize: 10.5,
                    fontWeight: FontWeight.w500,
                    height: 1.2,
                  ),
                ),
            ],
          ),
        ),
      ],
    );
  }
}

enum SouqBadgeTone { green, terracotta, neutral, danger, warning }

class SouqBadge extends StatelessWidget {
  final String label;
  final SouqBadgeTone tone;

  const SouqBadge({
    super.key,
    required this.label,
    this.tone = SouqBadgeTone.neutral,
  });

  factory SouqBadge.forStatus(String status, String localizedLabel) {
    switch (status) {
      case 'Approved':
      case 'Paid':
      case 'Delivered':
      case 'Completed':
        return SouqBadge(label: localizedLabel, tone: SouqBadgeTone.green);
      case 'Processing':
      case 'Shipped':
      case 'Reserved':
      case 'Pending':
        return SouqBadge(label: localizedLabel, tone: SouqBadgeTone.warning);
      case 'Cancelled':
      case 'Refunded':
      case 'Suspended':
        return SouqBadge(label: localizedLabel, tone: SouqBadgeTone.danger);
      default:
        return SouqBadge(label: localizedLabel, tone: SouqBadgeTone.neutral);
    }
  }

  @override
  Widget build(BuildContext context) {
    late final Color bg;
    late final Color fg;
    switch (tone) {
      case SouqBadgeTone.green:
        bg = SouqColors.brandPrimarySoft;
        fg = SouqColors.brandPrimary;
      case SouqBadgeTone.terracotta:
        bg = SouqColors.accentTerracottaSoft;
        fg = SouqColors.accentTerracotta;
      case SouqBadgeTone.danger:
        bg = SouqColors.statusDangerSoft;
        fg = SouqColors.statusDanger;
      case SouqBadgeTone.warning:
        bg = SouqColors.statusWarningSoft;
        fg = SouqColors.statusWarning;
      case SouqBadgeTone.neutral:
        bg = SouqColors.bgSurfaceAlt;
        fg = SouqColors.inkSecondary;
    }

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4.5),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(999),
        border: Border.all(color: fg.withValues(alpha: 0.16)),
      ),
      child: Text(
        label,
        maxLines: 1,
        overflow: TextOverflow.ellipsis,
        style: TextStyle(
          color: fg,
          fontSize: 11,
          fontWeight: FontWeight.w700,
          height: 1.15,
          letterSpacing: 0.15,
        ),
      ),
    );
  }
}

enum SouqToastTone { success, error, warning, info }

void showSouqToast(
  BuildContext context,
  String message, {
  SouqToastTone tone = SouqToastTone.success,
}) {
  showSouqToastOn(ScaffoldMessenger.of(context), message, tone: tone);
}

void showSouqToastOn(
  ScaffoldMessengerState messenger,
  String message, {
  SouqToastTone tone = SouqToastTone.success,
}) {
  late final Color accent;
  late final IconData icon;
  switch (tone) {
    case SouqToastTone.success:
      accent = SouqColors.statusSuccess;
      icon = Icons.check_circle_rounded;
    case SouqToastTone.error:
      accent = SouqColors.statusDanger;
      icon = Icons.error_outline_rounded;
    case SouqToastTone.warning:
      accent = SouqColors.statusWarning;
      icon = Icons.warning_amber_rounded;
    case SouqToastTone.info:
      accent = SouqColors.brandPrimary;
      icon = Icons.info_outline_rounded;
  }

  messenger
    ..hideCurrentSnackBar()
    ..showSnackBar(
      SnackBar(
        behavior: SnackBarBehavior.floating,
        backgroundColor: Colors.transparent,
        elevation: 0,
        padding: EdgeInsets.zero,
        margin: const EdgeInsets.fromLTRB(16, 0, 16, 12),
        duration: const Duration(milliseconds: 2800),
        content: Material(
          color: SouqColors.bgSurface,
          elevation: 6,
          shadowColor: Colors.black.withValues(alpha: 0.14),
          borderRadius: BorderRadius.circular(14),
          clipBehavior: Clip.antiAlias,
          child: Container(
            decoration: BoxDecoration(
              borderRadius: BorderRadius.circular(14),
              border: Border.all(color: SouqColors.borderStrong),
            ),
            child: IntrinsicHeight(
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Container(width: 4, color: accent),
                  Expanded(
                    child: Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 11),
                      child: Row(
                        children: [
                          Container(
                            width: 28,
                            height: 28,
                            decoration: BoxDecoration(
                              color: accent.withValues(alpha: 0.12),
                              shape: BoxShape.circle,
                            ),
                            child: Icon(icon, size: 17, color: accent),
                          ),
                          const SizedBox(width: 10),
                          Expanded(
                            child: Text(
                              message,
                              maxLines: 3,
                              overflow: TextOverflow.ellipsis,
                              style: const TextStyle(
                                color: SouqColors.inkPrimary,
                                fontSize: 13,
                                fontWeight: FontWeight.w600,
                                height: 1.3,
                              ),
                            ),
                          ),
                          const SizedBox(width: 4),
                          InkWell(
                            borderRadius: BorderRadius.circular(999),
                            onTap: messenger.hideCurrentSnackBar,
                            child: const Padding(
                              padding: EdgeInsets.all(4),
                              child: Icon(
                                Icons.close_rounded,
                                size: 16,
                                color: SouqColors.inkMuted,
                              ),
                            ),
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
      ),
    );
}

/// Memory-capped network image with downsampling cacheWidth and overflow-safe placeholder.
class SouqCachedImage extends StatelessWidget {
  final String resolvedUrl;
  final int cacheWidth;
  final double? width;
  final double? height;
  final BorderRadius? borderRadius;
  final BoxFit fit;
  final FilterQuality filterQuality;
  final String fallbackLabel;

  const SouqCachedImage({
    super.key,
    required this.resolvedUrl,
    this.cacheWidth = 420,
    this.width,
    this.height,
    this.borderRadius,
    this.fit = BoxFit.cover,
    this.filterQuality = FilterQuality.low,
    this.fallbackLabel = 'SC',
  });

  String _effectiveUrl() {
    if (!kIsWeb || resolvedUrl.isEmpty) return resolvedUrl;
    final uri = Uri.tryParse(resolvedUrl);
    if (uri == null ||
        (!uri.path.startsWith('/images/') && !uri.path.startsWith('/uploads/'))) {
      return resolvedUrl;
    }
    if (uri.queryParameters.containsKey('v')) return resolvedUrl;
    final qp = Map<String, String>.from(uri.queryParameters)..['v'] = '2';
    return uri.replace(queryParameters: qp).toString();
  }

  @override
  Widget build(BuildContext context) {
    final effectiveUrl = _effectiveUrl();
    final child = effectiveUrl.isEmpty
        ? _Placeholder(label: fallbackLabel)
        : Image.network(
            effectiveUrl,
            width: width,
            height: height,
            fit: fit,
            cacheWidth: cacheWidth,
            filterQuality: filterQuality,
            loadingBuilder: (context, img, progress) {
              if (progress == null) return img;
              return const ColoredBox(
                color: SouqColors.bgSand,
                child: Center(
                  child: SizedBox(
                    width: 18,
                    height: 18,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  ),
                ),
              );
            },
            errorBuilder: (_, _, _) => _Placeholder(label: fallbackLabel),
          );

    if (borderRadius != null) {
      return ClipRRect(borderRadius: borderRadius!, child: child);
    }
    return child;
  }
}

class _Placeholder extends StatelessWidget {
  final String label;
  const _Placeholder({required this.label});

  @override
  Widget build(BuildContext context) {
    return Container(
      color: SouqColors.bgSand,
      padding: const EdgeInsets.all(6),
      alignment: Alignment.center,
      child: LayoutBuilder(
        builder: (context, constraints) {
          final compactBox = constraints.maxHeight < 84 || constraints.maxWidth < 84;
          if (compactBox) {
            return const Icon(
              Icons.inventory_2_outlined,
              color: SouqColors.inkMuted,
              size: 22,
            );
          }
          return Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Icon(Icons.inventory_2_outlined, color: SouqColors.inkMuted, size: 26),
              const SizedBox(height: 4),
              Flexible(
                child: Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  textAlign: TextAlign.center,
                  style: const TextStyle(
                    color: SouqColors.inkMuted,
                    fontSize: 10.5,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
            ],
          );
        },
      ),
    );
  }
}

class SouqSectionCard extends StatelessWidget {
  final Widget child;
  final EdgeInsetsGeometry padding;
  final Color? color;

  const SouqSectionCard({
    super.key,
    required this.child,
    this.padding = const EdgeInsets.all(16),
    this.color,
  });

  @override
  Widget build(BuildContext context) {
    return Material(
      color: color ?? SouqColors.bgSurface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: const BorderSide(color: SouqColors.borderSubtle),
      ),
      clipBehavior: Clip.antiAlias,
      child: Padding(
        padding: padding,
        child: child,
      ),
    );
  }
}

class SouqKpiTile extends StatelessWidget {
  final String label;
  final String value;
  final String? hint;
  final Color? accentColor;

  const SouqKpiTile({
    super.key,
    required this.label,
    required this.value,
    this.hint,
    this.accentColor,
  });

  @override
  Widget build(BuildContext context) {
    return SouqSectionCard(
      padding: const EdgeInsets.all(14),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            label.toUpperCase(),
            maxLines: 2,
            overflow: TextOverflow.ellipsis,
            style: const TextStyle(
              color: SouqColors.inkMuted,
              fontSize: 10.5,
              fontWeight: FontWeight.w700,
              letterSpacing: 0.5,
              height: 1.25,
            ),
          ),
          const SizedBox(height: 6),
          FittedBox(
            fit: BoxFit.scaleDown,
            alignment: AlignmentDirectional.centerStart,
            child: Text(
              value,
              maxLines: 1,
              style: TextStyle(
                color: accentColor ?? SouqColors.inkPrimary,
                fontSize: 20,
                fontWeight: FontWeight.w800,
              ),
            ),
          ),
          if (hint != null && hint!.isNotEmpty) ...[
            const SizedBox(height: 3),
            Text(
              hint!,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(
                color: SouqColors.inkSecondary,
                fontSize: 11.5,
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class NotificationsBottomSheet extends StatelessWidget {
  final SouqAppState state;
  const NotificationsBottomSheet({super.key, required this.state});

  static Future<void> show(BuildContext context, SouqAppState state) {
    return showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      backgroundColor: SouqColors.bgCanvas,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => NotificationsBottomSheet(state: state),
    );
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: state,
      builder: (context, _) {
        final t = state.t;
        final items = state.notifications;
        return Directionality(
          textDirection: state.isArabic ? TextDirection.rtl : TextDirection.ltr,
          child: SafeArea(
            child: ConstrainedBox(
              constraints: BoxConstraints(
                maxHeight: MediaQuery.of(context).size.height * 0.72,
              ),
              child: Column(
                mainAxisSize: MainAxisSize.min,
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
                    padding: const EdgeInsets.fromLTRB(16, 14, 16, 8),
                    child: Row(
                      children: [
                        Expanded(
                          child: Row(
                            children: [
                              Flexible(
                                child: Text(
                                  t.pick('Notifications', 'الإشعارات'),
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(
                                    fontSize: 18,
                                    fontWeight: FontWeight.w800,
                                    color: SouqColors.inkPrimary,
                                  ),
                                ),
                              ),
                              if (state.unreadNotifications > 0) ...[
                                const SizedBox(width: 8),
                                SouqBadge(
                                  label: '${state.unreadNotifications}',
                                  tone: SouqBadgeTone.terracotta,
                                ),
                              ],
                            ],
                          ),
                        ),
                        if (items.any((n) => !n.isRead))
                          TextButton(
                            onPressed: state.markAllNotificationsRead,
                            child: Text(t.pick('Mark all read', 'تحديد الكل كمقروء')),
                          ),
                      ],
                    ),
                  ),
                  const Divider(height: 1, color: SouqColors.borderSubtle),
                  Flexible(
                    child: items.isEmpty
                        ? Padding(
                            padding: const EdgeInsets.all(32),
                            child: Column(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                const Icon(
                                  Icons.notifications_none_rounded,
                                  size: 36,
                                  color: SouqColors.inkMuted,
                                ),
                                const SizedBox(height: 10),
                                Text(
                                  t.pick('You are all caught up.', 'لا توجد إشعارات جديدة حالياً.'),
                                  style: const TextStyle(color: SouqColors.inkSecondary),
                                ),
                              ],
                            ),
                          )
                        : ListView.separated(
                            shrinkWrap: true,
                            padding: const EdgeInsets.all(12),
                            itemCount: items.length,
                            separatorBuilder: (_, _) => const SizedBox(height: 8),
                            itemBuilder: (_, index) {
                              final UserNotification n = items[index];
                              return InkWell(
                                borderRadius: BorderRadius.circular(14),
                                onTap: n.isRead ? null : () => state.markNotificationRead(n.id),
                                child: SouqSectionCard(
                                  padding: const EdgeInsets.all(12),
                                  color: n.isRead
                                      ? SouqColors.bgSurface
                                      : SouqColors.brandPrimarySoft.withValues(alpha: 0.45),
                                  child: Row(
                                    crossAxisAlignment: CrossAxisAlignment.start,
                                    children: [
                                      Icon(
                                        n.isRead
                                            ? Icons.notifications_outlined
                                            : Icons.notifications_active_rounded,
                                        size: 20,
                                        color: n.isRead
                                            ? SouqColors.inkMuted
                                            : SouqColors.brandPrimary,
                                      ),
                                      const SizedBox(width: 10),
                                      Expanded(
                                        child: Column(
                                          crossAxisAlignment: CrossAxisAlignment.start,
                                          children: [
                                            Row(
                                              children: [
                                                Expanded(
                                                  child: Text(
                                                    t.pick(n.titleEn, n.titleAr),
                                                    style: const TextStyle(
                                                      fontWeight: FontWeight.w700,
                                                      fontSize: 13.5,
                                                      color: SouqColors.inkPrimary,
                                                    ),
                                                  ),
                                                ),
                                                if (!n.isRead) ...[
                                                  const SizedBox(width: 6),
                                                  Container(
                                                    width: 8,
                                                    height: 8,
                                                    decoration: const BoxDecoration(
                                                      color: SouqColors.accentTerracotta,
                                                      shape: BoxShape.circle,
                                                    ),
                                                  ),
                                                ],
                                              ],
                                            ),
                                            const SizedBox(height: 4),
                                            Text(
                                              t.pick(n.messageEn, n.messageAr),
                                              style: const TextStyle(
                                                fontSize: 12.5,
                                                color: SouqColors.inkSecondary,
                                              ),
                                            ),
                                            const SizedBox(height: 6),
                                            Text(
                                              t.formatDate(n.createdAtUtc),
                                              style: const TextStyle(
                                                fontSize: 11,
                                                color: SouqColors.inkMuted,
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
              ),
            ),
          ),
        );
      },
    );
  }
}
