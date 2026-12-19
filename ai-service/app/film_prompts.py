"""The weekly film's screenplay (ADR-146).

    backend ──words + catalogue──► here ──► model ──► screenplay JSON
                                                         │
    backend validates it against the same catalogue ◄────┘ (rule R2)

The model draws nothing. It writes a short dialogue and, for every line, picks
*symbols* — which place, who speaks, their mood, their gesture — from lists
the backend sends. The app owns the drawings those symbols name, so a film
costs one text call and no image or video model at all.

The catalogue arrives with the request rather than living here, so adding a
place is a backend setting and the schema below is built from it: the model
cannot name a kitchen the app has no drawing of (rule R3).
"""

from __future__ import annotations

FILM_PROMPT_VERSION = "film-v3"

SYSTEM = (
    "You are a screenwriter for short animated films that help Arabic-speaking "
    "learners hear English vocabulary they studied this week used naturally in "
    "spoken dialogue. You write warm, simple, family-friendly scenes. You only "
    "output JSON that follows the schema."
)


def film_schema(places: list[str], roles: list[str], moods: list[str],
                actions: list[str]) -> dict:
    """The screenplay's shape, closed over the catalogue the backend sent."""
    return {
        "type": "object",
        "properties": {
            "title": {"type": "string",
                      "description": "A short English title for the film."},
            "title_ar": {"type": "string",
                         "description": "The same title in Arabic."},
            "premise_ar": {"type": "string",
                           "description": "One Arabic sentence: what happens."},
            "cast": {
                "type": "array",
                "items": {
                    "type": "object",
                    "properties": {
                        "id": {"type": "string",
                               "description": "Short id used by lines, e.g. c1."},
                        "role": {"type": "string", "enum": roles},
                        "name": {"type": "string",
                                 "description": "An English first name."},
                    },
                    "required": ["id", "role", "name"],
                },
            },
            "scenes": {
                "type": "array",
                "items": {
                    "type": "object",
                    "properties": {
                        "place": {"type": "string", "enum": places},
                        "time": {"type": "string", "enum": ["day", "evening", "night"]},
                        "lines": {
                            "type": "array",
                            "items": {
                                "type": "object",
                                "properties": {
                                    "speaker": {"type": "string",
                                                "description": "A cast id."},
                                    "mood": {"type": "string", "enum": moods},
                                    "action": {"type": "string", "enum": actions},
                                    "text": {"type": "string"},
                                    "used_words": {
                                        "type": "array",
                                        "items": {"type": "string"},
                                        "description": "Which of the learner's "
                                        "words this line uses, exactly as listed.",
                                    },
                                },
                                "required": ["speaker", "mood", "action", "text",
                                             "used_words"],
                            },
                        },
                    },
                    "required": ["place", "time", "lines"],
                },
            },
            "questions": {
                "type": "array",
                "description": "Multiple-choice questions about what happened.",
                "items": {
                    "type": "object",
                    "properties": {
                        "question": {"type": "string"},
                        "correct": {"type": "string"},
                        "wrong": {"type": "array", "items": {"type": "string"},
                                  "description": "Exactly three wrong answers."},
                    },
                    "required": ["question", "correct", "wrong"],
                },
            },
        },
        "required": ["title", "title_ar", "premise_ar", "cast", "scenes",
                     "questions"],
    }


def film_prompt(*, words: list[dict], level: str, target_lines: int,
                max_words_per_line: int, min_coverage: float,
                max_cast: int, max_scenes: int, roles: list[str],
                places: list[str], moods: list[str] | None = None,
                actions: list[str] | None = None,
                story_questions: int = 0) -> str:
    # Measured on Groq (film-v1): the enums in the schema were not enforced,
    # and moods such as "curious" or gestures such as "yawn" came back. The
    # lists are therefore spelled out in the prompt too, and the backend maps
    # anything else onto the nearest one regardless.
    moods = moods or []
    actions = actions or []
    listed = "\n".join(
        f'- "{w["text"]}" ({w.get("part_of_speech") or "?"}) — Arabic meaning: '
        f'{w.get("meaning") or "?"}'
        + (f'; definition: {w["definition"]}' if w.get("definition") else "")
        for w in words
    )
    # Written with the film, in the same call, because only the writer knows
    # what happened without reading it back (ADR-146).
    asked = (
        f"""10. Then write {story_questions} questions about what HAPPENED in the story —
   who, where, why, what went wrong, how it ended. English at {level} or
   easier, one correct answer and exactly three wrong ones that are plausible
   and clearly wrong to someone who watched. Never ask what a word means, and
   never ask about something the dialogue does not say."""
        if story_questions > 0
        else '10. Leave "questions" empty.'
    )
    # Measured (film-v1): asked for "about 20 lines", Groq wrote 13 — a
    # 58-second film. The count is therefore a floor, said twice.
    return f"""Write a short animated film of {target_lines} to {target_lines + 4} lines of
dialogue in total (count them — fewer is not acceptable) for a learner whose
English level is {level}.

THE LEARNER'S WORDS THIS WEEK:
{listed}

FIRST, THE STORY. Before writing any line, decide on one real situation with a
goal or a small problem — a lost key, a first day somewhere, a plan that goes
wrong, a surprise being prepared. The characters talk to each other about
THAT, the way people really do: questions, answers, reactions, jokes. The
learner's words appear where the story needs them. Many lines will contain
none of them, and that is good. NEVER write a line whose only purpose is to
show a word ("The garden feels tranquil." "Yes, it is serene.") — a line
like that is a dictionary example, not a film.
ONE story from the first line to the last: every scene continues the same
problem, someone says what the problem is within the first three lines, and the
last scene solves it. No line changes the subject. Once a word has been used it
does not have to come back — using it again only to repeat it spoils the story.

RULES
1. Use each word in exactly the meaning given — the Arabic meaning is the sense
   the learner studied. A word used in another sense does not count.
2. Use at least {round(min_coverage * 100)}% of the words. If a word does not
   fit the story, leave it out rather than forcing it. A synonym or a related
   word ("quiet" for "quietude") does not count as using it, so do not list it.
3. A word may be inflected naturally (gather → gathered, path → paths).
   In "used_words" write it exactly as listed above, not inflected.
4. Every line is natural spoken English that a real person would say, at most
   {max_words_per_line} words. Apart from the learner's words, keep the
   vocabulary at or below {level}.
5. 2-{max_cast} characters, chosen from these roles: {", ".join(roles)}.
   Give each an English first name. Two characters with the same role is fine
   only for friends.
6. 2-{max_scenes} scenes, each in one of these places: {", ".join(places)}.
   The story has a beginning, a small problem, and a warm ending.
7. For every line choose the speaker's mood and one gesture that suits what
   they say. Vary them; "idle" and "neutral" should not be most lines.
   mood MUST be one of: {", ".join(moods)}.
   action MUST be one of: {", ".join(actions)}.
   time MUST be one of: day, evening, night.
8. Do not use any Arabic in the dialogue. Do not mention that this is a lesson.
9. Again: {target_lines} to {target_lines + 4} lines across all scenes.
{asked}
"""
