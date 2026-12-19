import 'dart:async';
import 'dart:convert';
import 'dart:math' as math;

import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter/scheduler.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';
import '../../core/api/api_providers.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/widgets/app_widgets.dart';
import 'film_player_controller.dart';
import 'film_stage_painter.dart';

/// Whether the player makes sound. Widget tests turn it off: they have no
/// audio plugin.
final filmSilentProvider = Provider<bool>((_) => false);

/// The week's film (ADR-146).
///
/// Plays what the server made. Everything the screen shows — which words, what
/// is said, where the learner's words are, how long each line lasts — came
/// from there (R1). It tells the server twice: when the film opens, and when
/// it has played to its end, which is what opens the questions.
class WeeklyFilmScreen extends ConsumerStatefulWidget {
  const WeeklyFilmScreen({super.key, this.preview = false});

  /// The recorded sample in the app itself, not this learner's film. The
  /// server is told nothing about it and no questions follow it.
  final bool preview;

  @override
  ConsumerState<WeeklyFilmScreen> createState() => _WeeklyFilmScreenState();
}

class _WeeklyFilmScreenState extends ConsumerState<WeeklyFilmScreen> {
  WeeklyFilm? _film;
  FilmPlayerController? _player;
  Object? _error;
  bool _told = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _error = null);
    try {
      final film = widget.preview
          ? WeeklyFilm.fromJson(jsonDecode(
                  await rootBundle.loadString('assets/film_preview.json'))
              as Map<String, dynamic>)
          : await ref.read(wordOsApiProvider).weeklyFilm();
      final player =
          FilmPlayerController(film, silent: ref.read(filmSilentProvider));
      await player.prepare();
      if (!mounted) {
        player.dispose();
        return;
      }
      player.addListener(_ended);
      setState(() {
        _film = film;
        _player = player;
      });
      unawaited(_tell(watched: false));
      player.play();
    } catch (e) {
      if (mounted) setState(() => _error = e);
    }
  }

  void _ended() {
    if (_told || _player?.phase != FilmPhase.ended) return;
    _told = true;
    unawaited(_tell(watched: true));
  }

  /// Never in the film's way. If the ending does not get through, watching it
  /// again — or to the end a second time — says it again.
  Future<void> _tell({required bool watched}) async {
    if (widget.preview) return;
    try {
      await ref.read(wordOsApiProvider).reportFilm(watched: watched);
    } catch (_) {
      if (watched) _told = false;
    }
  }

  /// The questions open once the server knows the film was seen, so it is told
  /// first if the last attempt was lost.
  Future<void> _questions() async {
    if (!_told) await _tell(watched: true);
    if (mounted) context.pushReplacement(Routes.filmReview);
  }

  @override
  void dispose() {
    _player?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final film = _film;
    final player = _player;
    return Scaffold(
      appBar: AppBar(title: Text(s.weeklyFilm)),
      body: SafeArea(
        child: film != null && player != null
            ? _Player(
                film: film,
                player: player,
                onQuestions: widget.preview ? null : _questions,
              )
            : _error != null
                ? ErrorView.from(_error!, s, onRetry: _load)
                : BusyView(message: s.loading),
      ),
    );
  }
}

/// The film's stage with nobody saying anything yet — its poster.
class FilmPoster extends StatelessWidget {
  const FilmPoster({super.key});

  static const _cast = [
    FilmCastMember(id: 'a', role: 'mother', name: '', variant: 0),
    FilmCastMember(id: 'b', role: 'son', name: '', variant: 1),
    FilmCastMember(id: 'c', role: 'father', name: '', variant: 2),
  ];

  @override
  Widget build(BuildContext context) => CustomPaint(
        painter: FilmStagePainter(
          place: 'garden',
          time: 'day',
          clock: 0,
          cameraX: 0.5,
          zoom: 1,
          actors: [
            for (final (i, c) in _cast.indexed)
              ActorPose(
                member: c,
                mood: i == 1 ? 'excited' : 'happy',
                action: i == 1 ? 'wave' : 'idle',
                mouth: 0,
                speaking: false,
                actionSeconds: 0.4,
              ),
          ],
        ),
      );
}

class _Player extends ConsumerStatefulWidget {
  const _Player({required this.film, required this.player, required this.onQuestions});

  final WeeklyFilm film;
  final FilmPlayerController player;

  /// Null for the preview, which has none and says so instead.
  final VoidCallback? onQuestions;

  @override
  ConsumerState<_Player> createState() => _PlayerState();
}

class _PlayerState extends ConsumerState<_Player> with SingleTickerProviderStateMixin {
  late final Ticker _ticker;
  final ValueNotifier<int> _frame = ValueNotifier(0);
  bool _subtitles = true;
  double _camera = 0.5;
  double _zoom = 1;
  Duration _last = Duration.zero;
  final List<TapGestureRecognizer> _taps = [];

  @override
  void initState() {
    super.initState();
    _ticker = createTicker(_tick)..start();
    widget.player.addListener(_changed);
  }

  void _changed() {
    if (mounted) setState(() {});
  }

  void _tick(Duration now) {
    final dt = (now - _last).inMicroseconds / 1e6;
    _last = now;
    final p = widget.player;
    // The camera eases toward whoever is speaking, and back out on a title.
    var target = 0.5;
    var zoom = 1.0;
    if (p.phase == FilmPhase.playing) {
      final onStage = _onStage(p);
      final i = onStage.indexWhere((c) => c.id == p.line.speaker);
      if (i >= 0) {
        target = 0.5 + ((i + 1) / (onStage.length + 1) - 0.5) * 0.35;
        zoom = 1.07;
      }
    }
    final k = 1 - math.exp(-dt * 2.2);
    _camera += (target - _camera) * k;
    _zoom += (zoom - _zoom) * k;
    _frame.value++;
  }

  List<FilmCastMember> _onStage(FilmPlayerController p) {
    final ids = p.scene.castIds.isNotEmpty
        ? p.scene.castIds
        : p.scene.lines.map((l) => l.speaker).toSet().toList();
    return [for (final id in ids) ?widget.film.member(id)];
  }

  @override
  void dispose() {
    widget.player.removeListener(_changed);
    _ticker.dispose();
    _frame.dispose();
    for (final t in _taps) {
      t.dispose();
    }
    super.dispose();
  }

  void _showWord(String word) {
    final w = widget.film.word(word);
    if (w == null) return;
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (context) => Padding(
        padding: const EdgeInsets.fromLTRB(AppSpacing.lg, 0, AppSpacing.lg, AppSpacing.xl),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            EnglishText(w.text, style: context.text.headlineSmall, textAlign: TextAlign.center),
            const SizedBox(height: AppSpacing.xs),
            Text(w.meaning, style: context.text.titleLarge, textAlign: TextAlign.center),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final p = widget.player;
    final film = widget.film;
    final accent = context.palette.review;

    return ListView(
      padding: const EdgeInsets.all(AppSpacing.md),
      children: [
        if (widget.onQuestions == null) ...[
          AppCard(
            color: accent.withValues(alpha: 0.07),
            borderColor: accent.withValues(alpha: 0.35),
            child: Text(s.filmPreviewNote, style: context.text.bodySmall),
          ),
          const SizedBox(height: AppSpacing.sm),
        ],
        ClipRRect(
          borderRadius: AppRadii.cardBorder,
          child: AspectRatio(
            aspectRatio: 16 / 10,
            child: Stack(
              fit: StackFit.expand,
              children: [
                ValueListenableBuilder<int>(
                  valueListenable: _frame,
                  builder: (context, _, _) => CustomPaint(painter: _painterFor(p)),
                ),
                if (p.phase == FilmPhase.title) _TitleCard(film: film, scene: p.scene, first: p.position == 0),
                if (p.phase == FilmPhase.ended)
                  _EndCard(
                    onReplay: p.restart,
                    label: s.weeklyFilmReplay,
                    title: s.weeklyFilmTheEnd,
                  ),
                if (p.paused && p.phase != FilmPhase.ended)
                  ColoredBox(
                    color: Colors.black26,
                    child: Center(
                      child: IconButton.filled(
                        iconSize: 44,
                        onPressed: p.play,
                        icon: const Icon(Icons.play_arrow_rounded),
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
        const SizedBox(height: AppSpacing.xs),
        ValueListenableBuilder<int>(
          valueListenable: _frame,
          builder: (context, _, _) => ClipRRect(
            borderRadius: const BorderRadius.all(Radius.circular(4)),
            child: LinearProgressIndicator(
              value: p.progress,
              minHeight: 6,
              color: accent,
              backgroundColor: context.palette.trackRest,
            ),
          ),
        ),
        if (p.phase == FilmPhase.ended && widget.onQuestions != null) ...[
          const SizedBox(height: AppSpacing.md),
          FilledButton.icon(
            onPressed: widget.onQuestions,
            icon: const Icon(Icons.quiz_rounded),
            label: Text(s.weeklyFilmQuestions),
          ),
        ],
        const SizedBox(height: AppSpacing.sm),
        _controls(p, s),
        const SizedBox(height: AppSpacing.sm),
        AppCard(
          child: SizedBox(
            height: 112,
            child: _subtitles
                ? ValueListenableBuilder<int>(
                    valueListenable: _frame,
                    builder: (context, _, _) => _subtitle(p, accent),
                  )
                : Center(
                    child: Icon(Icons.hearing_rounded, size: 40, color: accent.withValues(alpha: 0.6)),
                  ),
          ),
        ),
        SwitchListTile(
          contentPadding: EdgeInsets.zero,
          value: _subtitles,
          onChanged: (v) => setState(() => _subtitles = v),
          title: Text(s.weeklyFilmSubtitles),
        ),
        const SizedBox(height: AppSpacing.sm),
        Text(film.title, style: context.text.titleMedium, textDirection: TextDirection.ltr),
        if (film.titleAr.isNotEmpty) Text(film.titleAr, style: context.text.bodyMedium),
        if (film.premiseAr.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.xxs),
          Text(film.premiseAr, style: context.text.bodySmall),
        ],
        const SizedBox(height: AppSpacing.lg),
        SectionHeader(
          title: widget.onQuestions == null ? s.filmPreviewWords : s.weeklyFilmYourWords,
          subtitle: widget.onQuestions == null
              ? null
              : s.weeklyFilmCoverage(film.usedCount, film.words.length),
        ),
        const SizedBox(height: AppSpacing.xs),
        Wrap(
          spacing: AppSpacing.xs,
          runSpacing: AppSpacing.xs,
          children: [
            for (final w in film.words)
              ActionChip(
                avatar: Icon(
                  w.used ? Icons.check_circle_rounded : Icons.remove_circle_outline_rounded,
                  size: 18,
                  color: w.used ? context.palette.success : context.colors.onSurface.withValues(alpha: 0.4),
                ),
                label: Text('${w.text} · ${w.meaning}'),
                tooltip: w.used ? null : s.weeklyFilmNotUsed,
                onPressed: () => _showWord(w.text),
              ),
          ],
        ),
        const SizedBox(height: AppSpacing.lg),
      ],
    );
  }

  FilmStagePainter _painterFor(FilmPlayerController p) {
    final onStage = _onStage(p);
    final speaking = p.phase == FilmPhase.playing;
    final lineSeconds = p.lineMs / 1000;
    return FilmStagePainter(
      place: p.scene.place,
      time: p.scene.time,
      clock: p.clock,
      cameraX: _camera,
      zoom: _zoom,
      actors: [
        for (final c in onStage)
          if (speaking && c.id == p.line.speaker)
            ActorPose(
              member: c,
              mood: p.line.mood,
              action: p.line.action,
              mouth: p.mouth,
              speaking: true,
              actionSeconds: lineSeconds,
            )
          else
            ActorPose(
              member: c,
              // Listeners react a little to what is said: a surprise
              // surprises them too; otherwise they simply attend.
              mood: speaking && p.line.mood == 'surprised' ? 'surprised' : 'neutral',
              action: 'idle',
              mouth: 0,
              speaking: false,
              actionSeconds: lineSeconds,
            ),
      ],
    );
  }

  Widget _controls(FilmPlayerController p, AppStrings s) {
    final playing = !p.paused && p.phase != FilmPhase.ended;
    return Row(
      mainAxisAlignment: MainAxisAlignment.center,
      children: [
        IconButton(
          onPressed: p.restart,
          icon: const Icon(Icons.replay_rounded),
        ),
        IconButton(
          onPressed: p.position > 0 ? () => p.seekLine(p.position - 1) : null,
          icon: const Icon(Icons.skip_previous_rounded),
        ),
        IconButton.filled(
          iconSize: 34,
          onPressed: playing ? p.pause : p.play,
          icon: Icon(playing ? Icons.pause_rounded : Icons.play_arrow_rounded),
        ),
        IconButton(
          onPressed: p.position < p.lineCount - 1 ? () => p.seekLine(p.position + 1) : null,
          icon: const Icon(Icons.skip_next_rounded),
        ),
        Text('${p.position + 1}/${p.lineCount}', style: context.text.labelMedium),
      ],
    );
  }

  Widget _subtitle(FilmPlayerController p, Color accent) {
    if (p.phase != FilmPhase.playing && p.phase != FilmPhase.ended && !p.paused) {
      return const SizedBox.shrink();
    }
    final line = p.line;
    final speaker = widget.film.member(line.speaker);
    final spokenTo = p.phase == FilmPhase.ended ? line.text.length : p.spokenTo;
    final base = context.text.titleMedium!;
    final dim = base.copyWith(color: context.colors.onSurface.withValues(alpha: 0.45));
    final said = base.copyWith(color: context.colors.onSurface);

    for (final t in _taps) {
      t.dispose();
    }
    _taps.clear();

    final spans = <InlineSpan>[];
    var at = 0;
    void plain(int end) {
      if (end <= at) return;
      final cut = spokenTo.clamp(at, end);
      if (cut > at) spans.add(TextSpan(text: line.text.substring(at, cut), style: said));
      if (end > cut) spans.add(TextSpan(text: line.text.substring(cut, end), style: dim));
      at = end;
    }

    for (final h in line.highlights) {
      if (h.charStart < at || h.charEnd > line.text.length) continue;
      plain(h.charStart);
      final tap = TapGestureRecognizer()..onTap = () => _showWord(h.word);
      _taps.add(tap);
      final heard = spokenTo >= h.charEnd;
      spans.add(TextSpan(
        text: line.text.substring(h.charStart, h.charEnd),
        recognizer: tap,
        style: base.copyWith(
          color: accent.withValues(alpha: heard ? 1 : 0.55),
          fontWeight: FontWeight.w800,
          decoration: TextDecoration.underline,
          decorationColor: accent,
        ),
      ));
      at = h.charEnd;
    }
    plain(line.text.length);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (speaker != null)
          Text(
            speaker.name,
            style: context.text.labelLarge?.copyWith(color: accent),
            textDirection: TextDirection.ltr,
          ),
        const SizedBox(height: AppSpacing.xxs),
        Expanded(
          child: Directionality(
            textDirection: TextDirection.ltr,
            child: Align(
              alignment: Alignment.topLeft,
              child: Text.rich(TextSpan(children: spans)),
            ),
          ),
        ),
      ],
    );
  }
}

class _TitleCard extends ConsumerWidget {
  const _TitleCard({required this.film, required this.scene, required this.first});

  final WeeklyFilm film;
  final FilmScene scene;
  final bool first;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    return ColoredBox(
      color: Colors.black.withValues(alpha: 0.62),
      child: Center(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (first)
              Text(
                film.title,
                textDirection: TextDirection.ltr,
                textAlign: TextAlign.center,
                style: context.text.headlineSmall?.copyWith(color: Colors.white, fontWeight: FontWeight.w800),
              ),
            const SizedBox(height: AppSpacing.xs),
            Text(
              '${s.filmPlace(scene.place)} · ${s.filmTime(scene.time)}',
              style: context.text.titleSmall?.copyWith(color: Colors.white70),
            ),
          ],
        ),
      ),
    );
  }
}

class _EndCard extends StatelessWidget {
  const _EndCard({required this.onReplay, required this.label, required this.title});

  final VoidCallback onReplay;
  final String label;
  final String title;

  @override
  Widget build(BuildContext context) => ColoredBox(
        color: Colors.black.withValues(alpha: 0.6),
        child: Center(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(title, style: context.text.headlineSmall?.copyWith(color: Colors.white)),
              const SizedBox(height: AppSpacing.sm),
              FilledButton.icon(
                // The theme's buttons are full-width; on top of the stage
                // that reads as a banner, not a button.
                style: FilledButton.styleFrom(minimumSize: const Size(0, 44)),
                onPressed: onReplay,
                icon: const Icon(Icons.replay_rounded),
                label: Text(label),
              ),
            ],
          ),
        ),
      );
}
