using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace WordOs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Gamification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "achievement_definitions",
                columns: table => new
                {
                    Key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Category = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Metric = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Threshold = table.Column<int>(type: "integer", nullable: false),
                    TitleAr = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    TitleEn = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DescriptionAr = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DescriptionEn = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Xp = table.Column<int>(type: "integer", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_achievement_definitions", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "reward_profiles",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TotalXp = table.Column<int>(type: "integer", nullable: false),
                    Shield = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ShieldReachedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AvatarStage = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AvatarReachedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CelebratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reward_profiles", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_reward_profiles_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reward_steps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Track = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RankKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReachedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reward_steps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_reward_steps_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "xp_transactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    SourceKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Points = table.Column<int>(type: "integer", nullable: false),
                    BasePoints = table.Column<int>(type: "integer", nullable: false),
                    Campaign = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xp_transactions", x => x.Id);
                    table.CheckConstraint("CK_xp_transactions_points", "\"Points\" > 0");
                    table.ForeignKey(
                        name: "FK_xp_transactions_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_achievements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AchievementKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    UnlockedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_achievements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_achievements_achievement_definitions_AchievementKey",
                        column: x => x.AchievementKey,
                        principalTable: "achievement_definitions",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_achievements_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "achievement_definitions",
                columns: new[] { "Key", "Active", "Category", "DescriptionAr", "DescriptionEn", "EndsOn", "Metric", "SortOrder", "StartsOn", "Threshold", "TitleAr", "TitleEn", "UpdatedAt", "UpdatedBy", "Xp" },
                values: new object[,]
                {
                    { "ACTIVE_1", true, "ActiveVocabulary", "أوصل كلمة واحدة إلى المفردات النشطة.", "Take one word all the way to Active Vocabulary.", null, "ActiveWords", 21, null, 1, "أول كلمة نشطة", "First Active Word", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 30 },
                    { "ACTIVE_10", true, "ActiveVocabulary", "أوصل 10 كلمات إلى المفردات النشطة.", "Take 10 words to Active Vocabulary.", null, "ActiveWords", 23, null, 10, "10 كلمات نشطة", "10 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 80 },
                    { "ACTIVE_100", true, "ActiveVocabulary", "أوصل 100 كلمة إلى المفردات النشطة.", "Take 100 words to Active Vocabulary.", null, "ActiveWords", 27, null, 100, "100 كلمة نشطة", "100 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 500 },
                    { "ACTIVE_20", true, "ActiveVocabulary", "أوصل 20 كلمة إلى المفردات النشطة.", "Take 20 words to Active Vocabulary.", null, "ActiveWords", 24, null, 20, "20 كلمة نشطة", "20 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 120 },
                    { "ACTIVE_250", true, "Special", "أوصل 250 كلمة إلى المفردات النشطة.", "Take 250 words to Active Vocabulary.", null, "ActiveWords", 84, null, 250, "250 كلمة نشطة", "250 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 1000 },
                    { "ACTIVE_30", true, "ActiveVocabulary", "أوصل 30 كلمة إلى المفردات النشطة.", "Take 30 words to Active Vocabulary.", null, "ActiveWords", 25, null, 30, "30 كلمة نشطة", "30 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 160 },
                    { "ACTIVE_5", true, "ActiveVocabulary", "أوصل 5 كلمات إلى المفردات النشطة.", "Take 5 words to Active Vocabulary.", null, "ActiveWords", 22, null, 5, "5 كلمات نشطة", "5 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 50 },
                    { "ACTIVE_50", true, "ActiveVocabulary", "أوصل 50 كلمة إلى المفردات النشطة.", "Take 50 words to Active Vocabulary.", null, "ActiveWords", 26, null, 50, "50 كلمة نشطة", "50 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 250 },
                    { "ACTIVE_500", true, "Special", "أوصل 500 كلمة إلى المفردات النشطة.", "Take 500 words to Active Vocabulary.", null, "ActiveWords", 85, null, 500, "500 كلمة نشطة", "500 Active Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 2000 },
                    { "DAYS_10", true, "Consistency", "أكمل نشاطًا تعليميًا في 10 أيام مختلفة.", "Finish a learning activity on 10 different days.", null, "LearningDays", 62, null, 10, "10 أيام تعلّم", "10 Learning Days", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 60 },
                    { "DAYS_30", true, "Consistency", "أكمل نشاطًا تعليميًا في 30 يومًا مختلفًا.", "Finish a learning activity on 30 different days.", null, "LearningDays", 63, null, 30, "30 يوم تعلّم", "30 Learning Days", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 200 },
                    { "DAYS_5", true, "Consistency", "أكمل نشاطًا تعليميًا في 5 أيام مختلفة.", "Finish a learning activity on 5 different days.", null, "LearningDays", 61, null, 5, "5 أيام تعلّم", "5 Learning Days", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 30 },
                    { "FIRST_ACTIVE_30_DAYS", true, "Special", "أوصل أول كلمة إلى المفردات النشطة خلال 30 يومًا من انضمامك.", "Activate your first word within 30 days of joining.", null, "FirstActiveWithinDays", 81, null, 30, "انطلاقة سريعة", "Fast Start", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 100 },
                    { "FIRST_FILM", true, "Special", "شاهد فيلم كلماتك وأجب عن أسئلته.", "Watch the film of your words and answer its questions.", null, "FilmsCompleted", 82, null, 1, "أول فيلم أسبوعي", "First Weekly Film", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 50 },
                    { "FIRST_WEEKLY_CYCLE", true, "Special", "أكمل أسبوعًا منتظمًا واختمه بالمراجعة الأسبوعية.", "Finish a consistent week and close it with the weekly review.", null, "WeeklyCycles", 83, null, 1, "أول دورة أسبوعية", "First Weekly Cycle", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 60 },
                    { "LISTENING_MASTER", true, "SkillMastery", "اجتز مهارة الاستماع في 20 كلمة.", "Pass Listening with 20 words.", null, "ListeningPassed", 42, null, 20, "متقن الاستماع", "Listening Master", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 100 },
                    { "READING_MASTER", true, "SkillMastery", "اجتز مهارة القراءة في 20 كلمة.", "Pass Reading with 20 words.", null, "ReadingPassed", 41, null, 20, "متقن القراءة", "Reading Master", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 100 },
                    { "SPEAKING_MASTER", true, "SkillMastery", "اجتز مهارة التحدّث في 20 كلمة.", "Pass Speaking with 20 words.", null, "SpeakingPassed", 43, null, 20, "متقن التحدّث", "Speaking Master", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 100 },
                    { "SPELLING_MASTER", true, "SkillMastery", "اجتز مهارة الإملاء في 20 كلمة.", "Pass Spelling with 20 words.", null, "SpellingPassed", 44, null, 20, "متقن الإملاء", "Spelling Master", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 100 },
                    { "WEEK_CONSISTENT", true, "Consistency", "تعلّم في معظم أيام أسبوع واحد.", "Learn on most days of one week.", null, "ConsistentWeeks", 64, null, 1, "أسبوع منتظم", "Consistent Week", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 50 },
                    { "WORDS_10", true, "WordCollection", "أضف 10 كلمات إلى مفرداتك.", "Add 10 words to your vocabulary.", null, "WordsAdded", 2, null, 10, "10 كلمات", "10 Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 15 },
                    { "WORDS_100", true, "WordCollection", "أضف 100 كلمة إلى مفرداتك.", "Add 100 words to your vocabulary.", null, "WordsAdded", 6, null, 100, "100 كلمة", "100 Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 120 },
                    { "WORDS_20", true, "WordCollection", "أضف 20 كلمة إلى مفرداتك.", "Add 20 words to your vocabulary.", null, "WordsAdded", 3, null, 20, "20 كلمة", "20 Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 25 },
                    { "WORDS_30", true, "WordCollection", "أضف 30 كلمة إلى مفرداتك.", "Add 30 words to your vocabulary.", null, "WordsAdded", 4, null, 30, "30 كلمة", "30 Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 35 },
                    { "WORDS_5", true, "WordCollection", "أضف 5 كلمات إلى مفرداتك.", "Add 5 words to your vocabulary.", null, "WordsAdded", 1, null, 5, "أول 5 كلمات", "First 5 Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 10 },
                    { "WORDS_50", true, "WordCollection", "أضف 50 كلمة إلى مفرداتك.", "Add 50 words to your vocabulary.", null, "WordsAdded", 5, null, 50, "50 كلمة", "50 Words", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 60 },
                    { "WRITING_MASTER", true, "SkillMastery", "اجتز مهارة الكتابة في 20 كلمة.", "Pass Writing with 20 words.", null, "WritingPassed", 45, null, 20, "متقن الكتابة", "Writing Master", new DateTimeOffset(new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 100 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_reward_steps_once",
                table: "reward_steps",
                columns: new[] { "UserId", "Track", "RankKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_achievements_AchievementKey",
                table: "user_achievements",
                column: "AchievementKey");

            migrationBuilder.CreateIndex(
                name: "ix_user_achievements_once",
                table: "user_achievements",
                columns: new[] { "UserId", "AchievementKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_xp_transactions_once",
                table: "xp_transactions",
                columns: new[] { "UserId", "SourceKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reward_profiles");

            migrationBuilder.DropTable(
                name: "reward_steps");

            migrationBuilder.DropTable(
                name: "user_achievements");

            migrationBuilder.DropTable(
                name: "xp_transactions");

            migrationBuilder.DropTable(
                name: "achievement_definitions");
        }
    }
}
