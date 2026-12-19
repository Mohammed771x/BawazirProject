using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WordOs.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// One identity per event, the standard names, and the learning events
    /// history should have had (ADR-143).
    /// </summary>
    /// <remarks>
    /// The log began in ADR-125 without the facts other tables already held.
    /// Those are written into it here, once, from those tables — so "a learning
    /// session" means the same before today and after. Every row added carries
    /// <c>"backfilled": true</c>, which is also how <see cref="Down"/> finds
    /// them again. Nothing is invented: an attempt made before attempts were
    /// recorded stays unrecorded.
    ///
    /// The ids are <c>md5(key)::uuid</c>, the value <c>AnalyticsEventId.From</c>
    /// computes, so the service cannot write a second copy of anything here.
    /// </remarks>
    public partial class StandardAnalyticsEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EventId",
                table: "analytics_events",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.CreateIndex(
                name: "IX_analytics_events_EventId",
                table: "analytics_events",
                column: "EventId",
                unique: true);

            migrationBuilder.Sql("""
                UPDATE analytics_events SET "Name" = CASE "Name"
                    WHEN 'app_opened' THEN 'app_open'
                    WHEN 'app_backgrounded' THEN 'app_background'
                    ELSE 'skill_attempt_submitted' END
                WHERE "Name" IN ('app_opened', 'app_backgrounded', 'answer_submitted');

                -- Writing and Speaking recorded their answers only under the
                -- judgement's own name; an attempt is now one name at every skill.
                INSERT INTO analytics_events ("EventId", "UserId", "Name", "Source", "OccurredAt", "ReceivedAt",
                    "AppSessionId", "SessionId", "WordId", "Skill", "Attempt", "Result", "DurationMs", "ContentLevel",
                    "AppVersion", "Platform", "PropsJson")
                SELECT md5('backfill:attempt:' || e."Id")::uuid, e."UserId", 'skill_attempt_submitted', 'Server',
                    e."OccurredAt", now(), e."AppSessionId", e."SessionId", e."WordId", e."Skill", e."Attempt",
                    e."Result", e."DurationMs", e."ContentLevel", e."AppVersion", e."Platform", '{"backfilled": true}'
                FROM analytics_events e
                WHERE e."Name" IN ('writing_evaluated', 'speaking_turn')
                ON CONFLICT ("EventId") DO NOTHING;

                -- The word's own history.
                INSERT INTO analytics_events ("EventId", "UserId", "Name", "Source", "OccurredAt", "ReceivedAt",
                    "WordId", "PropsJson")
                SELECT md5(x.name || ':' || x."WordId")::uuid, w."UserId", x.name, 'Server', x.at, now(),
                    x."WordId", '{"backfilled": true}'
                FROM (SELECT "WordId", min("CreatedAt") AS at,
                             CASE "Type" WHEN 'Added' THEN 'word_added' ELSE 'word_activated' END AS name
                      FROM word_events WHERE "Type" IN ('Added', 'EnteredActive')
                      GROUP BY "WordId", "Type") x
                JOIN words w ON w."Id" = x."WordId"
                ON CONFLICT ("EventId") DO NOTHING;

                INSERT INTO analytics_events ("EventId", "UserId", "Name", "Source", "OccurredAt", "ReceivedAt",
                    "WordId", "Skill", "Attempt", "Result", "PropsJson")
                SELECT md5('backfill:decision:' || e."Id")::uuid, w."UserId",
                    CASE e."Type" WHEN 'SkillPassed' THEN 'skill_passed' ELSE 'skill_failed' END, 'Server',
                    e."CreatedAt", now(), e."WordId", e."Skill",
                    row_number() OVER (PARTITION BY e."WordId", e."Skill" ORDER BY e."CreatedAt", e."Id"),
                    CASE e."Type" WHEN 'SkillPassed' THEN 'pass' ELSE 'fail' END, '{"backfilled": true}'
                FROM word_events e JOIN words w ON w."Id" = e."WordId"
                WHERE e."Type" IN ('SkillPassed', 'SkillFailed')
                ON CONFLICT ("EventId") DO NOTHING;

                -- Every exercise and review there is evidence of: the rows still
                -- here, and the abandoned ones whose only trace is their event.
                -- An ordinary table, dropped below: the production role may create
                -- tables, and need not be allowed temporary ones.
                CREATE TABLE known_sessions AS
                SELECT s."Id" AS id, s."UserId" AS user_id, s."Skill" AS skill, 'skill' AS kind,
                    s."IsPractice" AS practice, s."StartedAt" AS opened_at,
                    s."CompletedAt" AS ended_at, 'completed' AS outcome,
                    CASE WHEN s."Skill" <> 'Spelling' THEN replace(s."LevelUsed", 'Plus', '_PLUS') END AS level,
                    EXISTS (SELECT 1 FROM session_items i WHERE i."SessionId" = s."Id" AND i."Attempts" > 0)
                        OR s."TranscriptJson" LIKE '%"FromAi":false%' AS answered
                FROM skill_sessions s
                UNION ALL
                (SELECT DISTINCT ON (e."SessionId") e."SessionId", e."UserId", e."Skill", 'skill',
                    coalesce((e."PropsJson" ->> 'practice')::boolean, false),
                    e."OccurredAt" - make_interval(secs => coalesce(e."DurationMs", 0) / 1000.0),
                    e."OccurredAt", 'abandoned', e."ContentLevel",
                    coalesce((e."PropsJson" ->> 'answered')::int, 0) > 0
                        OR EXISTS (SELECT 1 FROM analytics_events t
                                   WHERE t."SessionId" = e."SessionId" AND t."Name" = 'speaking_turn')
                FROM analytics_events e
                WHERE e."Name" = 'session_abandoned' AND e."SessionId" IS NOT NULL
                    AND NOT EXISTS (SELECT 1 FROM skill_sessions s WHERE s."Id" = e."SessionId")
                ORDER BY e."SessionId", e."OccurredAt")
                UNION ALL
                SELECT r."Id", r."UserId", NULL, 'review', r."IsPractice", r."StartedAt", r."CompletedAt",
                    'completed', NULL,
                    EXISTS (SELECT 1 FROM weekly_review_items i WHERE i."ReviewId" = r."Id" AND i."Attempts" > 0)
                FROM weekly_reviews r;

                INSERT INTO analytics_events ("EventId", "UserId", "Name", "Source", "OccurredAt", "ReceivedAt",
                    "SessionId", "Skill", "ContentLevel", "PropsJson")
                SELECT md5('practice_started:' || k.id)::uuid, k.user_id, 'practice_started', 'Server', k.opened_at,
                    now(), k.id, k.skill, k.level, jsonb_build_object('practice', k.practice, 'backfilled', true)
                FROM known_sessions k WHERE k.kind = 'skill'
                ON CONFLICT ("EventId") DO NOTHING;

                INSERT INTO analytics_events ("EventId", "UserId", "Name", "Source", "OccurredAt", "ReceivedAt",
                    "SessionId", "Skill", "ContentLevel", "PropsJson")
                SELECT md5('learning_session_started:' || k.id)::uuid, k.user_id, 'learning_session_started', 'Server',
                    -- The first answer's own time where it was recorded.
                    coalesce((SELECT min(t."OccurredAt") FROM analytics_events t WHERE t."SessionId" = k.id
                              AND t."Name" IN ('skill_attempt_submitted', 'review_answered')), k.opened_at),
                    now(), k.id, k.skill, k.level,
                    jsonb_build_object('kind', k.kind, 'practice', k.practice, 'backfilled', true)
                FROM known_sessions k WHERE k.answered
                ON CONFLICT ("EventId") DO NOTHING;

                INSERT INTO analytics_events ("EventId", "UserId", "Name", "Source", "OccurredAt", "ReceivedAt",
                    "SessionId", "Skill", "ContentLevel", "PropsJson")
                SELECT md5('learning_session_ended:' || k.id)::uuid, k.user_id, 'learning_session_ended', 'Server',
                    k.ended_at, now(), k.id, k.skill, k.level,
                    jsonb_build_object('kind', k.kind, 'practice', k.practice, 'outcome', k.outcome, 'backfilled', true)
                FROM known_sessions k WHERE k.answered AND k.ended_at IS NOT NULL
                ON CONFLICT ("EventId") DO NOTHING;

                INSERT INTO analytics_events ("EventId", "UserId", "Name", "Source", "OccurredAt", "ReceivedAt",
                    "SessionId", "PropsJson")
                SELECT md5('review_completed:' || k.id)::uuid, k.user_id, 'review_completed', 'Server', k.ended_at,
                    now(), k.id, '{"backfilled": true}'
                FROM known_sessions k
                WHERE k.kind = 'review' AND k.answered AND NOT k.practice AND k.ended_at IS NOT NULL
                ON CONFLICT ("EventId") DO NOTHING;

                DROP TABLE known_sessions;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM analytics_events WHERE ("PropsJson" ->> 'backfilled')::boolean;
                UPDATE analytics_events SET "Name" = CASE "Name"
                    WHEN 'app_open' THEN 'app_opened'
                    WHEN 'app_background' THEN 'app_backgrounded'
                    ELSE 'answer_submitted' END
                WHERE "Name" IN ('app_open', 'app_background')
                   OR ("Name" = 'skill_attempt_submitted' AND "Skill" NOT IN ('Writing', 'Speaking'));
                """);

            migrationBuilder.DropIndex(
                name: "IX_analytics_events_EventId",
                table: "analytics_events");

            migrationBuilder.DropColumn(
                name: "EventId",
                table: "analytics_events");
        }
    }
}
