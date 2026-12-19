"""The weekly film's screenplay route (ADR-146)."""

from __future__ import annotations

import pytest

from app import film_prompts

CATALOGUE = dict(places=["kitchen", "park"], roles=["father", "girl"],
                 moods=["happy", "neutral"], actions=["wave", "idle"])


def prompt(**kw) -> str:
    base = dict(words=[{"text": "gather", "meaning": "يجمع", "part_of_speech": "v"}],
                level="A2", target_lines=22, max_words_per_line=18, min_coverage=0.7,
                max_cast=3, max_scenes=3, **CATALOGUE)
    return film_prompts.film_prompt(**{**base, **kw})


def test_the_schema_closes_over_the_catalogue_and_is_balanced():
    schema = film_prompts.film_schema(**CATALOGUE)
    line = schema["properties"]["scenes"]["items"]["properties"]["lines"]["items"]["properties"]
    assert schema["properties"]["scenes"]["items"]["properties"]["place"]["enum"] == ["kitchen", "park"]
    assert line["mood"]["enum"] == ["happy", "neutral"]
    assert set(schema["required"]) == set(schema["properties"])


def test_the_prompt_carries_the_words_their_meaning_and_the_floor():
    text = prompt()
    assert '"gather"' in text and "يجمع" in text
    assert text.count("22 to 26 lines") == 2


@pytest.mark.parametrize("count, expected", [(3, "write 3 questions"), (0, 'Leave "questions" empty')])
def test_story_questions_are_asked_for_in_the_same_call(count, expected):
    assert expected in prompt(story_questions=count)
