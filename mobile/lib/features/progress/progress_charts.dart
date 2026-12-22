import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_tokens.dart';

/// The two charts of the progress page (ADR-148), drawn by hand like the
/// admin site's: a bar for a count, a line for a share.
///
/// Time runs in the reading direction, so an Arabic page starts at the right.
/// Every figure is also in the text: over each bar, and for a line in the
/// caption of the week that is selected.

/// One column. [segments] are stacked from the bottom up.
class ProgressBar {
  const ProgressBar({
    required this.label,
    required this.segments,
    required this.semantics,
    this.emphasised = false,
    this.faded = false,
    this.mark,
  });

  final String label;
  final List<(double, Color)> segments;
  final String semantics;
  final bool emphasised;
  final bool faded;

  /// Drawn under the label: a learning day's tick, say.
  final Widget? mark;

  double get total => segments.fold(0, (sum, s) => sum + s.$1);
}

class ProgressBars extends StatelessWidget {
  const ProgressBars({super.key, required this.bars, this.height = 92});

  final List<ProgressBar> bars;
  final double height;

  @override
  Widget build(BuildContext context) {
    final top = bars.fold(1.0, (m, b) => math.max(m, b.total));
    final ink = context.colors.onSurface;

    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        for (final bar in bars)
          Expanded(
            child: Semantics(
              label: bar.semantics,
              excludeSemantics: true,
              child: Column(
                children: [
                  SizedBox(
                    height: height,
                    child: Column(
                      mainAxisAlignment: MainAxisAlignment.end,
                      children: [
                        // Scaled down rather than clipped: a learner's text
                        // size must not push the number into the next bar.
                        if (bar.total > 0)
                          Flexible(
                            child: FittedBox(
                              child: Text(
                                '${bar.total.round()}',
                                style: context.text.labelMedium,
                              ),
                            ),
                          ),
                        const SizedBox(height: 2),
                        _column(context, bar, top),
                      ],
                    ),
                  ),
                  const SizedBox(height: AppSpacing.xxs),
                  Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 1),
                    child: FittedBox(
                      child: Text(
                        bar.label,
                        style: context.text.labelSmall?.copyWith(
                          color: ink.withValues(
                            alpha: bar.emphasised ? 1 : 0.6,
                          ),
                          fontWeight: bar.emphasised
                              ? FontWeight.w800
                              : FontWeight.w500,
                        ),
                      ),
                    ),
                  ),
                  if (bar.mark != null) ...[
                    const SizedBox(height: AppSpacing.xxs),
                    bar.mark!,
                  ],
                ],
              ),
            ),
          ),
      ],
    );
  }

  Widget _column(BuildContext context, ProgressBar bar, double top) {
    const width = 22.0;
    final room = height * 0.68;
    if (bar.total == 0) {
      // A stub on the baseline: nothing that day, not nothing known.
      return Container(
        width: width,
        height: 3,
        decoration: BoxDecoration(
          color: context.palette.border.withValues(alpha: bar.faded ? 0.5 : 1),
          borderRadius: const BorderRadius.all(Radius.circular(2)),
        ),
      );
    }

    final drawn = bar.segments.where((s) => s.$1 > 0).toList();
    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        for (final (i, (value, color)) in drawn.reversed.indexed) ...[
          if (i > 0) const SizedBox(height: 2),
          Container(
            width: width,
            height: math.max(4, room * value / top),
            decoration: BoxDecoration(
              color: color,
              borderRadius: BorderRadius.vertical(
                top: i == 0 ? const Radius.circular(4) : Radius.zero,
              ),
            ),
          ),
        ],
      ],
    );
  }
}

/// A share by week, 0 to 100%. A week without a figure is a gap in the line.
class ProgressLine extends ConsumerStatefulWidget {
  const ProgressLine({
    super.key,
    required this.values,
    required this.captions,
    required this.color,
  });

  final List<double?> values;

  /// What each week is called, for the line under the chart.
  final List<String> captions;
  final Color color;

  @override
  ConsumerState<ProgressLine> createState() => _ProgressLineState();
}

class _ProgressLineState extends ConsumerState<ProgressLine> {
  int? _touched;

  /// The week whose figure is written out: the one touched, or the latest.
  int get _selected {
    final touched = _touched;
    if (touched != null && touched < widget.values.length) return touched;
    final last = widget.values.lastIndexWhere((v) => v != null);
    return last < 0 ? widget.values.length - 1 : last;
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    String figure(int i) => widget.values[i] == null
        ? s.weekNoFigure
        : s.percent(widget.values[i]!);
    final rtl = Directionality.of(context) == TextDirection.rtl;
    final quiet = context.text.labelSmall?.copyWith(
      color: context.colors.onSurface.withValues(alpha: 0.6),
    );

    return Semantics(
      label: [
        for (var i = 0; i < widget.values.length; i++)
          '${widget.captions[i]}: ${figure(i)}',
      ].join('. '),
      excludeSemantics: true,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text.rich(
            TextSpan(
              children: [
                TextSpan(text: '${widget.captions[_selected]}: '),
                TextSpan(
                  text: figure(_selected),
                  style: const TextStyle(fontWeight: FontWeight.w800),
                ),
              ],
            ),
            style: context.text.bodySmall,
          ),
          const SizedBox(height: AppSpacing.xs),
          Row(
            children: [
              // The three rules the painter draws, named.
              SizedBox(
                width: 32,
                height: _LinePainter.height,
                child: Column(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    for (final share in const [1.0, 0.5, 0.0])
                      SizedBox(
                        height: 2 * _LinePainter.inset,
                        child: FittedBox(
                          child: Text(s.percent(share), style: quiet),
                        ),
                      ),
                  ],
                ),
              ),
              const SizedBox(width: AppSpacing.xxs),
              Expanded(
                child: LayoutBuilder(
                  builder: (context, box) {
                    void pick(double x) {
                      final along = rtl ? box.maxWidth - x : x;
                      final step = box.maxWidth / widget.values.length;
                      setState(
                        () => _touched = (along / step).floor().clamp(
                          0,
                          widget.values.length - 1,
                        ),
                      );
                    }

                    return GestureDetector(
                      behavior: HitTestBehavior.opaque,
                      onTapDown: (d) => pick(d.localPosition.dx),
                      onHorizontalDragUpdate: (d) => pick(d.localPosition.dx),
                      child: CustomPaint(
                        size: Size(box.maxWidth, _LinePainter.height),
                        painter: _LinePainter(
                          values: widget.values,
                          selected: _selected,
                          color: widget.color,
                          grid: context.palette.border,
                          surface: context.colors.surface,
                          rtl: rtl,
                        ),
                      ),
                    );
                  },
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xxs),
          Row(
            mainAxisAlignment: MainAxisAlignment.spaceBetween,
            children: [
              Flexible(child: Text(widget.captions.first, style: quiet)),
              const SizedBox(width: AppSpacing.sm),
              Flexible(
                child: Text(
                  widget.captions.last,
                  style: quiet,
                  textAlign: TextAlign.end,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _LinePainter extends CustomPainter {
  _LinePainter({
    required this.values,
    required this.selected,
    required this.color,
    required this.grid,
    required this.surface,
    required this.rtl,
  });

  final List<double?> values;
  final int selected;
  final Color color;
  final Color grid;
  final Color surface;
  final bool rtl;

  static const height = 110.0;
  static const inset = 8.0;

  @override
  void paint(Canvas canvas, Size size) {
    final step = size.width / values.length;
    Offset at(int i) {
      final x = step * (i + 0.5);
      return Offset(
        rtl ? size.width - x : x,
        inset + (size.height - 2 * inset) * (1 - values[i]!.clamp(0.0, 1.0)),
      );
    }

    // 0, 50 and 100%: enough to read a height by, quiet enough to ignore.
    final rule = Paint()
      ..color = grid
      ..strokeWidth = 1;
    for (final share in const [0.0, 0.5, 1.0]) {
      final y = inset + (size.height - 2 * inset) * (1 - share);
      canvas.drawLine(Offset(0, y), Offset(size.width, y), rule);
    }

    final line = Paint()
      ..color = color
      ..strokeWidth = 2.5
      ..strokeCap = StrokeCap.round;
    for (var i = 1; i < values.length; i++) {
      if (values[i] == null || values[i - 1] == null) continue;
      canvas.drawLine(at(i - 1), at(i), line);
    }
    for (var i = 0; i < values.length; i++) {
      if (values[i] == null) continue;
      final r = i == selected ? 6.0 : 4.0;
      canvas
        ..drawCircle(at(i), r + 2, Paint()..color = surface)
        ..drawCircle(at(i), r, Paint()..color = color);
    }
  }

  @override
  bool shouldRepaint(_LinePainter old) =>
      old.values != values ||
      old.selected != selected ||
      old.color != color ||
      old.surface != surface ||
      old.rtl != rtl;
}

/// A coloured square and what it stands for.
class LegendDot extends StatelessWidget {
  const LegendDot({super.key, required this.color, required this.label});

  final Color color;
  final String label;

  @override
  Widget build(BuildContext context) => Row(
    mainAxisSize: MainAxisSize.min,
    children: [
      Container(
        width: 10,
        height: 10,
        decoration: BoxDecoration(
          color: color,
          borderRadius: const BorderRadius.all(Radius.circular(3)),
        ),
      ),
      const SizedBox(width: 6),
      Flexible(child: Text(label, style: context.text.labelSmall)),
    ],
  );
}
