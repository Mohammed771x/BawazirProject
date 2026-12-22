using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace WordOs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SmartNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "NotificationId",
                table: "weekly_reviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "NotificationId",
                table: "skill_sessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResumedAt",
                table: "skill_sessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "notification_campaigns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CampaignName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    NotificationType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Situation = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    TitleTemplate = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    BodyTemplate = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    DeepLink = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_campaigns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "user_notification_preferences",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    NotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    PreferredTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TimeZone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    QuietHoursStart = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    QuietHoursEnd = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    SkillNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    ReviewNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    DailyMissionNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    WeeklyFilmNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    ProgressNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    SystemPermission = table.Column<bool>(type: "boolean", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_notification_preferences", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_user_notification_preferences_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notification_logs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                    NotificationType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Situation = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Body = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    DeepLink = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RelatedWordId = table.Column<Guid>(type: "uuid", nullable: true),
                    RelatedSkill = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    DailyMissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    DutyKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ScheduledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeliveredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FailureReason = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_notification_logs_daily_missions_DailyMissionId",
                        column: x => x.DailyMissionId,
                        principalTable: "daily_missions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_notification_logs_notification_campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "notification_campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_notification_logs_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_notification_logs_words_RelatedWordId",
                        column: x => x.RelatedWordId,
                        principalTable: "words",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "notification_events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NotificationId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    EventProperties = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_notification_events_notification_logs_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "notification_logs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_notification_events_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "notification_campaigns",
                columns: new[] { "Id", "BodyTemplate", "CampaignName", "CreatedAt", "DeepLink", "IsActive", "Language", "NotificationType", "Situation", "TitleTemplate" },
                values: new object[,]
                {
                    { new Guid("0c47e700-0000-4000-8000-000000000001"), "لديك {words} بانتظارك. لنتدرّب!", "skill_ready", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/session/{skill}", true, "ar", "SkillReady", "SkillReady", "مهارة {skill} جاهزة!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000002"), "You have {words} waiting for you. Let's practise!", "skill_ready", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/session/{skill}", true, "en", "SkillReady", "SkillReady", "Your {skill} skill is ready!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000003"), "جاهز للتدريب الآن: {words}. خمس دقائق تكفي.", "skill_ready_short", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/session/{skill}", true, "ar", "SkillReady", "SkillReady", "حان وقت {skill}" },
                    { new Guid("0c47e700-0000-4000-8000-000000000004"), "Ready to practise now: {words}. Five minutes is enough.", "skill_ready_short", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/session/{skill}", true, "en", "SkillReady", "SkillReady", "Time for {skill}" },
                    { new Guid("0c47e700-0000-4000-8000-000000000005"), "أكمل أنشطة اليوم وواصل التقدم نحو المفردات النشطة.", "mission_waiting", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "ar", "DailyMission", "MissionWaiting", "مهمتك اليومية بانتظارك!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000006"), "Complete today's learning activities and keep progressing toward Active Vocabulary.", "mission_waiting", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "en", "DailyMission", "MissionWaiting", "Your Daily Mission is waiting!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000007"), "خمس دقائق اليوم تكفي لتتقدّم كلماتك خطوة.", "mission_waiting_short", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "ar", "DailyMission", "MissionWaiting", "دقائق لمهمة اليوم؟" },
                    { new Guid("0c47e700-0000-4000-8000-000000000008"), "Five minutes today is enough to move your words forward.", "mission_waiting_short", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "en", "DailyMission", "MissionWaiting", "A few minutes for today's mission?" },
                    { new Guid("0c47e700-0000-4000-8000-000000000009"), "المتبقي لإكمالها: {activities}.", "mission_unfinished", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "ar", "DailyMission", "MissionUnfinished", "بدأت مهمة اليوم، أكملها" },
                    { new Guid("0c47e700-0000-4000-8000-000000000010"), "Left to finish it: {activities}.", "mission_unfinished", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "en", "DailyMission", "MissionUnfinished", "You've started today's mission" },
                    { new Guid("0c47e700-0000-4000-8000-000000000011"), "مراجعة مفرداتك جاهزة. اختبر ذاكرتك اليوم!", "review_challenge", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/weekly-review", true, "ar", "VocabularyReview", "ReviewChallenge", "هل تتذكر كلماتك؟" },
                    { new Guid("0c47e700-0000-4000-8000-000000000012"), "Your vocabulary review is ready. Test your memory today!", "review_challenge", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/weekly-review", true, "en", "VocabularyReview", "ReviewChallenge", "Can you remember your words?" },
                    { new Guid("0c47e700-0000-4000-8000-000000000013"), "راجعها في دقائق: {word_list}", "review_difficult", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "ar", "VocabularyReview", "ReviewDifficult", "هل تتذكر هذه الكلمات؟" },
                    { new Guid("0c47e700-0000-4000-8000-000000000014"), "Go over them in a few minutes: {word_list}", "review_difficult", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/mission", true, "en", "VocabularyReview", "ReviewDifficult", "Can you remember these words?" },
                    { new Guid("0c47e700-0000-4000-8000-000000000015"), "شاهد كلماتك تنبض بالحياة في قصة صُنعت لك.", "weekly_film", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/weekly-film", true, "ar", "WeeklyFilm", "WeeklyFilm", "قصتك الأسبوعية بانتظارك!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000016"), "Watch your vocabulary come to life in a story made for you.", "weekly_film", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/weekly-film", true, "en", "WeeklyFilm", "WeeklyFilm", "Your weekly English story is waiting!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000017"), "على بُعد مهارة واحدة: {words}. أكملها اليوم.", "almost_active", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/session/{skill}", true, "ar", "Progress", "AlmostActive", "اقتربت من المفردات النشطة!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000018"), "One skill away: {words}. Complete it today.", "almost_active", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/session/{skill}", true, "en", "Progress", "AlmostActive", "You're getting closer to Active Vocabulary!" },
                    { new Guid("0c47e700-0000-4000-8000-000000000019"), "أضف أول كلمة، لن تأخذ منك دقيقة.", "first_word", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/add-word", true, "ar", "Progress", "FirstWord", "ابدأ بكلمة واحدة" },
                    { new Guid("0c47e700-0000-4000-8000-000000000020"), "Add your first word. It takes less than a minute.", "first_word", new DateTimeOffset(new DateTime(2026, 12, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/add-word", true, "en", "Progress", "FirstWord", "Start with one word" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_weekly_reviews_NotificationId",
                table: "weekly_reviews",
                column: "NotificationId",
                filter: "\"NotificationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_skill_sessions_NotificationId",
                table: "skill_sessions",
                column: "NotificationId",
                filter: "\"NotificationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_notification_campaigns_CampaignName_Language",
                table: "notification_campaigns",
                columns: new[] { "CampaignName", "Language" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_events_NotificationId",
                table: "notification_events",
                column: "NotificationId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_events_SubjectId",
                table: "notification_events",
                column: "SubjectId",
                filter: "\"SubjectId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_notification_events_UserId_Timestamp",
                table: "notification_events",
                columns: new[] { "UserId", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_CampaignId",
                table: "notification_logs",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_DailyMissionId",
                table: "notification_logs",
                column: "DailyMissionId");

            migrationBuilder.CreateIndex(
                name: "ix_notification_logs_one_per_duty",
                table: "notification_logs",
                columns: new[] { "UserId", "DutyKey" },
                unique: true,
                filter: "\"Status\" NOT IN ('Cancelled', 'Failed')");

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_RelatedWordId",
                table: "notification_logs",
                column: "RelatedWordId");

            migrationBuilder.CreateIndex(
                name: "ix_notification_logs_scheduled",
                table: "notification_logs",
                column: "ScheduledAt",
                filter: "\"Status\" = 'Scheduled'");

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_UserId_OpenedAt",
                table: "notification_logs",
                columns: new[] { "UserId", "OpenedAt" },
                filter: "\"OpenedAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_UserId_ScheduledAt",
                table: "notification_logs",
                columns: new[] { "UserId", "ScheduledAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_skill_sessions_notification_logs_NotificationId",
                table: "skill_sessions",
                column: "NotificationId",
                principalTable: "notification_logs",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_weekly_reviews_notification_logs_NotificationId",
                table: "weekly_reviews",
                column: "NotificationId",
                principalTable: "notification_logs",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // As in ProductDecisions: Neon gives tables made by wordos_migrator
            // no privileges for the service's role unless granted here.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'wordos_app') THEN
                        GRANT SELECT, INSERT, UPDATE, DELETE ON user_notification_preferences,
                            notification_campaigns, notification_logs, notification_events TO wordos_app;
                    END IF;
                END
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_skill_sessions_notification_logs_NotificationId",
                table: "skill_sessions");

            migrationBuilder.DropForeignKey(
                name: "FK_weekly_reviews_notification_logs_NotificationId",
                table: "weekly_reviews");

            migrationBuilder.DropTable(
                name: "notification_events");

            migrationBuilder.DropTable(
                name: "user_notification_preferences");

            migrationBuilder.DropTable(
                name: "notification_logs");

            migrationBuilder.DropTable(
                name: "notification_campaigns");

            migrationBuilder.DropIndex(
                name: "IX_weekly_reviews_NotificationId",
                table: "weekly_reviews");

            migrationBuilder.DropIndex(
                name: "IX_skill_sessions_NotificationId",
                table: "skill_sessions");

            migrationBuilder.DropColumn(
                name: "NotificationId",
                table: "weekly_reviews");

            migrationBuilder.DropColumn(
                name: "NotificationId",
                table: "skill_sessions");

            migrationBuilder.DropColumn(
                name: "ResumedAt",
                table: "skill_sessions");
        }
    }
}
