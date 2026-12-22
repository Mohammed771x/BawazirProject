import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';
import '../../core/api/api_providers.dart';
import '../../core/api/server_revision.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/widgets/app_widgets.dart';
import '../words/word_widgets.dart';

/// The words now at one stage of the journey (ADR-148): at a skill, or Active
/// when [skill] is null. Tapping one opens its own five skills.
class StageWordsScreen extends ConsumerStatefulWidget {
  const StageWordsScreen({super.key, this.skill});

  final SkillType? skill;

  @override
  ConsumerState<StageWordsScreen> createState() => _StageWordsScreenState();
}

class _StageWordsScreenState extends ConsumerState<StageWordsScreen> {
  static const _step = 30;

  /// The server's cap on one page.
  static const _most = 100;

  List<Word>? _words;
  bool _more = false;
  bool _busy = false;
  Object? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  /// The next page, or with [again] everything that was on screen afresh.
  Future<void> _load({bool again = false}) async {
    if (_busy) return;
    final have = again ? const <Word>[] : _words ?? const <Word>[];
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final page = await ref
          .read(wordOsApiProvider)
          .words(
            skill: widget.skill,
            state: widget.skill == null ? WordState.active : null,
            offset: have.length,
            pageSize: again
                ? (_words?.length ?? _step).clamp(_step, _most)
                : _step,
          );
      if (!mounted) return;
      final seen = {for (final w in have) w.id};
      setState(() {
        _words = [...have, ...page.items.where((w) => !seen.contains(w.id))];
        _more = page.hasMore && page.items.isNotEmpty;
      });
    } catch (e) {
      if (mounted) setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    // A word opened from here can be deleted or given another meaning.
    ref.listen(serverRevisionProvider, (_, _) => _load(again: true));

    final words = _words;
    final name = widget.skill == null
        ? s.wordsActive
        : s.skillName(widget.skill!);

    return Scaffold(
      appBar: AppBar(
        title: Text(widget.skill == null ? name : s.wordsAtStage(name)),
      ),
      body: SafeArea(
        child: words == null
            ? _error == null
                  ? BusyView(message: s.loading)
                  : ErrorView.from(_error!, s, onRetry: _load)
            : words.isEmpty
            ? EmptyState(icon: Icons.inbox_rounded, title: s.noWordsAtStage)
            : ListView.separated(
                padding: const EdgeInsets.all(AppSpacing.md),
                itemCount: words.length + (_more ? 1 : 0),
                separatorBuilder: (_, _) =>
                    const SizedBox(height: AppSpacing.xs),
                itemBuilder: (context, i) => i == words.length
                    ? Center(
                        child: TextButton(
                          onPressed: _busy ? null : _load,
                          child: Text(s.loadMore),
                        ),
                      )
                    : WordTile(
                        word: words[i],
                        onTap: () => context.push(Routes.word(words[i].id)),
                      ),
              ),
      ),
    );
  }
}
