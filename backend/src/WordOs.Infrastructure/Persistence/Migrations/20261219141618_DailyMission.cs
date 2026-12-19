using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WordOs.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The Daily Mission (ADR-145) and the weekly film (ADR-146).
    /// </summary>
    /// <remarks>
    /// Additive: seven new tables, and nullable or defaulted columns on three
    /// existing ones. The running API keeps working against it, so it is
    /// applied before the deploy. `words` and `word_skill_states` are not
    /// touched at all.
    /// </remarks>
    public partial class DailyMission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DailyMissionId",
                table: "weekly_reviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "weekly_reviews",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Weekly");

            migrationBuilder.AlterColumn<Guid>(
                name: "WordId",
                table: "weekly_review_items",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<string>(
                name: "Prompt",
                table: "weekly_review_items",
                type: "character varying(512)",
                maxLength: 512,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128);

            migrationBuilder.AddColumn<string>(
                name: "Context",
                table: "weekly_review_items",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "weekly_review_items",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Meaning");

            migrationBuilder.AddColumn<Guid>(
                name: "DailyMissionId",
                table: "skill_sessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "product_settings",
                columns: table => new
                {
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ValueJson = table.Column<string>(type: "jsonb", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_product_settings", x => x.Key);
                    table.ForeignKey(
                        name: "FK_product_settings_users_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "weekly_films",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CycleStart = table.Column<DateOnly>(type: "date", nullable: false),
                    CycleEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    WordsCutoffAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    WordIds = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    UsedWordIds = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    Level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ScriptJson = table.Column<string>(type: "jsonb", nullable: true),
                    QuestionsJson = table.Column<string>(type: "jsonb", nullable: true),
                    AudioPack = table.Column<byte[]>(type: "bytea", nullable: true),
                    AiModel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PromptVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AiTokens = table.Column<int>(type: "integer", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AttemptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GeneratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WatchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weekly_films", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weekly_films_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "daily_missions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    MissionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    UtcOffsetMinutes = table.Column<int>(type: "integer", nullable: false),
                    MissionType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TotalItems = table.Column<int>(type: "integer", nullable: false),
                    CompletedItems = table.Column<int>(type: "integer", nullable: false),
                    CompletionPercentage = table.Column<int>(type: "integer", nullable: false),
                    ReinforcementMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    WeeklyCycleStart = table.Column<DateOnly>(type: "date", nullable: true),
                    WeeklyCycleEnd = table.Column<DateOnly>(type: "date", nullable: true),
                    FilmId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_missions", x => x.Id);
                    table.CheckConstraint("CK_daily_missions_percentage", "\"CompletionPercentage\" BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_daily_missions_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_daily_missions_weekly_films_FilmId",
                        column: x => x.FilmId,
                        principalTable: "weekly_films",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "daily_mission_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    WordId = table.Column<Guid>(type: "uuid", nullable: true),
                    Skill = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ItemType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PriorityScore = table.Column<double>(type: "double precision", nullable: true),
                    IncorrectAttempts = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_mission_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_daily_mission_items_daily_missions_MissionId",
                        column: x => x.MissionId,
                        principalTable: "daily_missions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_daily_mission_items_words_WordId",
                        column: x => x.WordId,
                        principalTable: "words",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "supplemental_review_sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DailyMissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    TotalWords = table.Column<int>(type: "integer", nullable: false),
                    CorrectAnswers = table.Column<int>(type: "integer", nullable: false),
                    IncorrectAnswers = table.Column<int>(type: "integer", nullable: false),
                    AccuracyPercentage = table.Column<double>(type: "double precision", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplemental_review_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_supplemental_review_sessions_daily_missions_DailyMissionId",
                        column: x => x.DailyMissionId,
                        principalTable: "daily_missions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_supplemental_review_sessions_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_supplemental_review_sessions_weekly_reviews_ReviewId",
                        column: x => x.ReviewId,
                        principalTable: "weekly_reviews",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "word_reinforcement_history",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    WordId = table.Column<Guid>(type: "uuid", nullable: false),
                    DailyMissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReinforcementMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    SourceType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SelectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PresentedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewCount = table.Column<int>(type: "integer", nullable: false),
                    LastReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CooldownUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FirstAnswerCorrect = table.Column<bool>(type: "boolean", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_reinforcement_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_word_reinforcement_history_daily_missions_DailyMissionId",
                        column: x => x.DailyMissionId,
                        principalTable: "daily_missions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_word_reinforcement_history_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_word_reinforcement_history_words_WordId",
                        column: x => x.WordId,
                        principalTable: "words",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "supplemental_review_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    WordId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalWordState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PriorityScore = table.Column<double>(type: "double precision", nullable: true),
                    SelectedAnswer = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    IsCorrect = table.Column<bool>(type: "boolean", nullable: false),
                    AttemptNumber = table.Column<int>(type: "integer", nullable: false),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplemental_review_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_supplemental_review_items_supplemental_review_sessions_Revi~",
                        column: x => x.ReviewSessionId,
                        principalTable: "supplemental_review_sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_supplemental_review_items_words_WordId",
                        column: x => x.WordId,
                        principalTable: "words",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_weekly_reviews_DailyMissionId",
                table: "weekly_reviews",
                column: "DailyMissionId");

            migrationBuilder.CreateIndex(
                name: "IX_skill_sessions_DailyMissionId",
                table: "skill_sessions",
                column: "DailyMissionId");

            migrationBuilder.CreateIndex(
                name: "IX_daily_mission_items_MissionId_ItemType_WordId_Skill",
                table: "daily_mission_items",
                columns: new[] { "MissionId", "ItemType", "WordId", "Skill" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_daily_mission_items_WordId",
                table: "daily_mission_items",
                column: "WordId");

            migrationBuilder.CreateIndex(
                name: "IX_daily_missions_FilmId",
                table: "daily_missions",
                column: "FilmId");

            migrationBuilder.CreateIndex(
                name: "IX_daily_missions_MissionDate",
                table: "daily_missions",
                column: "MissionDate");

            migrationBuilder.CreateIndex(
                name: "ix_daily_missions_one_per_day",
                table: "daily_missions",
                columns: new[] { "UserId", "MissionDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_product_settings_UpdatedBy",
                table: "product_settings",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_supplemental_review_items_ReviewSessionId_WordId_AttemptNum~",
                table: "supplemental_review_items",
                columns: new[] { "ReviewSessionId", "WordId", "AttemptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplemental_review_items_WordId",
                table: "supplemental_review_items",
                column: "WordId");

            migrationBuilder.CreateIndex(
                name: "IX_supplemental_review_sessions_DailyMissionId",
                table: "supplemental_review_sessions",
                column: "DailyMissionId");

            migrationBuilder.CreateIndex(
                name: "IX_supplemental_review_sessions_ReviewId",
                table: "supplemental_review_sessions",
                column: "ReviewId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplemental_review_sessions_UserId_Status",
                table: "supplemental_review_sessions",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_weekly_films_CycleEnd",
                table: "weekly_films",
                column: "CycleEnd",
                filter: "\"AudioPack\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_weekly_films_one_per_week",
                table: "weekly_films",
                columns: new[] { "UserId", "CycleStart" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_word_reinforcement_history_DailyMissionId_WordId_SourceType",
                table: "word_reinforcement_history",
                columns: new[] { "DailyMissionId", "WordId", "SourceType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_word_reinforcement_history_UserId_WordId_CooldownUntil",
                table: "word_reinforcement_history",
                columns: new[] { "UserId", "WordId", "CooldownUntil" });

            migrationBuilder.CreateIndex(
                name: "IX_word_reinforcement_history_WordId",
                table: "word_reinforcement_history",
                column: "WordId");

            migrationBuilder.AddForeignKey(
                name: "FK_skill_sessions_daily_missions_DailyMissionId",
                table: "skill_sessions",
                column: "DailyMissionId",
                principalTable: "daily_missions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_weekly_reviews_daily_missions_DailyMissionId",
                table: "weekly_reviews",
                column: "DailyMissionId",
                principalTable: "daily_missions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Missions' own rounds go first: a question about a film's story is
            // about no word, and the column returns to requiring one. Weekly
            // reviews and practice are untouched.
            migrationBuilder.Sql("""DELETE FROM weekly_reviews WHERE "Purpose" IN ('Reinforcement', 'Film')""");

            migrationBuilder.DropForeignKey(
                name: "FK_skill_sessions_daily_missions_DailyMissionId",
                table: "skill_sessions");

            migrationBuilder.DropForeignKey(
                name: "FK_weekly_reviews_daily_missions_DailyMissionId",
                table: "weekly_reviews");

            migrationBuilder.DropTable(
                name: "daily_mission_items");

            migrationBuilder.DropTable(
                name: "product_settings");

            migrationBuilder.DropTable(
                name: "supplemental_review_items");

            migrationBuilder.DropTable(
                name: "word_reinforcement_history");

            migrationBuilder.DropTable(
                name: "supplemental_review_sessions");

            migrationBuilder.DropTable(
                name: "daily_missions");

            migrationBuilder.DropTable(
                name: "weekly_films");

            migrationBuilder.DropIndex(
                name: "IX_weekly_reviews_DailyMissionId",
                table: "weekly_reviews");

            migrationBuilder.DropIndex(
                name: "IX_skill_sessions_DailyMissionId",
                table: "skill_sessions");

            migrationBuilder.DropColumn(
                name: "DailyMissionId",
                table: "weekly_reviews");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "weekly_reviews");

            migrationBuilder.DropColumn(
                name: "Context",
                table: "weekly_review_items");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "weekly_review_items");

            migrationBuilder.DropColumn(
                name: "DailyMissionId",
                table: "skill_sessions");

            migrationBuilder.AlterColumn<Guid>(
                name: "WordId",
                table: "weekly_review_items",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Prompt",
                table: "weekly_review_items",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(512)",
                oldMaxLength: 512);
        }
    }
}
