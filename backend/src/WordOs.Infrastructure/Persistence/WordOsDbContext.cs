using Microsoft.EntityFrameworkCore;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Levels;
using WordOs.Domain.Lexicon;
using WordOs.Domain.Missions;
using WordOs.Domain.Notifications;
using WordOs.Domain.Placement;
using WordOs.Domain.Review;
using WordOs.Domain.Progress;
using WordOs.Domain.Rewards;
using WordOs.Domain.Sessions;
using WordOs.Domain.Users;
using WordOs.Domain.Words;

namespace WordOs.Infrastructure.Persistence;

/// <summary>
/// The WordOS database.
/// </summary>
/// <remarks>
/// The schema is defined here and created by EF Core migrations — never by
/// hand, and never from the client. Constraints enforce the rules rather than
/// trusting application code (docs/07-SECURITY.md §10): the duplicate rule is a
/// unique index, and the daily target range is a check constraint.
///
/// Everything goes through parameterised queries; there is no raw SQL built
/// from user input anywhere in this project.
/// </remarks>
public class WordOsDbContext(
    DbContextOptions<WordOsDbContext> options,
    WordOsConfiguration? configuration = null)
    : DbContext(options)
{
    /// <summary>
    /// Which dictionary a **search** reads (ADR-096).
    /// </summary>
    /// <remarks>
    /// Optional so that design-time tooling and the tests, which build a
    /// context from options alone, keep working; they get the first edition,
    /// which is the same answer the service gives until the setting is moved.
    /// </remarks>
    private string ActiveEdition =>
        configuration?.LexiconEdition ?? LexiconEditions.OewnAwn;

    public DbSet<WeeklyReport> WeeklyReports => Set<WeeklyReport>();

    public DbSet<User> Users => Set<User>();

    public DbSet<UserInterest> UserInterests => Set<UserInterest>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>One-time codes for a forgotten password (ADR-078).</summary>
    public DbSet<PasswordResetCode> PasswordResetCodes => Set<PasswordResetCode>();

    public DbSet<SkillLevel> SkillLevels => Set<SkillLevel>();

    public DbSet<LevelChangeRecord> LevelChanges => Set<LevelChangeRecord>();

    /// <summary>The append-only activity log (Part 3 §34–§35).</summary>
    public DbSet<ActivityEvent> ActivityEvents => Set<ActivityEvent>();

    /// <summary>What learners have written to the Owner (ADR-053).</summary>
    public DbSet<FeedbackMessage> FeedbackMessages => Set<FeedbackMessage>();

    /// <summary>Attempt history, AI judgements and on-screen behaviour (ADR-125).</summary>
    public DbSet<AnalyticsEvent> AnalyticsEvents => Set<AnalyticsEvent>();

    public DbSet<AdminNote> AdminNotes => Set<AdminNote>();

    public DbSet<AdminInquiry> AdminInquiries => Set<AdminInquiry>();

    public DbSet<AdminAuditEvent> AdminAuditEvents => Set<AdminAuditEvent>();

    public DbSet<ProductDecision> ProductDecisions => Set<ProductDecision>();

    public DbSet<ProductChange> ProductChanges => Set<ProductChange>();

    public DbSet<AiConversation> AiConversations => Set<AiConversation>();

    public DbSet<AiMessage> AiMessages => Set<AiMessage>();

    public DbSet<Word> Words => Set<Word>();

    public DbSet<WordSkillState> WordSkillStates => Set<WordSkillState>();

    public DbSet<WordEvent> WordEvents => Set<WordEvent>();

    public DbSet<LexiconEntry> LexiconEntries => Set<LexiconEntry>();

    /// <summary>
    /// The dictionary a learner searches — the active edition only.
    /// </summary>
    /// <remarks>
    /// Two editions share the table (ADR-096), and which query wants which is
    /// not a detail to be remembered at each call site, so the distinction has
    /// a name:
    ///
    /// <list type="bullet">
    /// <item><see cref="ActiveLexicon"/> — <b>discovery</b>. Looking a word up,
    /// searching by its Arabic meaning, defining a word tapped in a passage.
    /// These decide what a learner may add, so they must read one dictionary
    /// and not two.</item>
    /// <item><see cref="LexiconEntries"/> — <b>resolution</b>. Reading the row
    /// behind a word a learner already owns, by its sense id or lemma. These
    /// are deliberately edition-blind: a word added last month must still
    /// resolve after the setting moves, or switching dictionary would quietly
    /// break vocabularies that were built under the other one.</item>
    /// </list>
    /// </remarks>
    public IQueryable<LexiconEntry> ActiveLexicon =>
        LexiconEntries.Where(l => l.Edition == ActiveEdition);

    public DbSet<PlacementSession> PlacementSessions => Set<PlacementSession>();

    public DbSet<PlacementAnswer> PlacementAnswers => Set<PlacementAnswer>();

    public DbSet<SkillSession> SkillSessions => Set<SkillSession>();

    public DbSet<SessionItem> SessionItems => Set<SessionItem>();

    public DbSet<WordExposure> WordExposures => Set<WordExposure>();

    public DbSet<WeeklyReview> WeeklyReviews => Set<WeeklyReview>();

    public DbSet<WeeklyReviewItem> WeeklyReviewItems => Set<WeeklyReviewItem>();

    // ── The Daily Mission (ADR-145, ADR-146) ────────────────────────────────
    public DbSet<DailyMission> DailyMissions => Set<DailyMission>();

    public DbSet<DailyMissionItem> DailyMissionItems => Set<DailyMissionItem>();

    public DbSet<SupplementalReviewSession> SupplementalReviewSessions => Set<SupplementalReviewSession>();

    public DbSet<SupplementalReviewItem> SupplementalReviewItems => Set<SupplementalReviewItem>();

    public DbSet<WordReinforcement> WordReinforcements => Set<WordReinforcement>();

    public DbSet<WeeklyFilm> WeeklyFilms => Set<WeeklyFilm>();

    /// <summary>Settings the Owner edits in the admin site, over the deployed ones.</summary>
    public DbSet<ProductSetting> ProductSettings => Set<ProductSetting>();

    // ── Rewards (ADR-151). Beside the pipeline: nothing in it reads them. ──
    public DbSet<AchievementDefinition> AchievementDefinitions => Set<AchievementDefinition>();

    public DbSet<UserAchievement> UserAchievements => Set<UserAchievement>();

    public DbSet<XpTransaction> XpTransactions => Set<XpTransaction>();

    public DbSet<RewardStep> RewardSteps => Set<RewardStep>();

    public DbSet<RewardProfile> RewardProfiles => Set<RewardProfile>();

    // ── Notifications (ADR-147) ─────────────────────────────────────────────
    public DbSet<NotificationPreferences> NotificationPreferences => Set<NotificationPreferences>();

    public DbSet<NotificationCampaign> NotificationCampaigns => Set<NotificationCampaign>();

    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    public DbSet<NotificationEvent> NotificationEvents => Set<NotificationEvent>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Keys are generated by the domain (Guid.CreateVersion7 in each
        // entity), never by the store.
        //
        // This must be declared. EF otherwise infers ValueGeneratedOnAdd for a
        // Guid key and then decides Added-vs-Modified by whether the key is
        // still the default value — so an entity that assigned its own id in a
        // property initialiser looks like a row that already exists. EF emits
        // UPDATE, matches nothing, and throws a concurrency exception. It cost
        // two debugging rounds before the pattern was clear.
        foreach (var entity in b.Model.GetEntityTypes())
        {
            var key = entity.FindPrimaryKey()?.Properties
                .SingleOrDefault(p => p.ClrType == typeof(Guid));
            key?.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
        }

        // Enums are stored as text, not ordinals: a readable database, and
        // inserting a value in the middle of an enum can never silently
        // re-map existing rows.
        b.Entity<WeeklyReport>(e =>
        {
            e.ToTable("weekly_reports");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.WeekStart }).IsUnique();
            e.HasIndex(x => x.WeekEnd);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.ReportStatus).HasMaxLength(16);
            e.Property(x => x.ReportDataJson).HasColumnType("jsonb");
            e.Property(x => x.ViewedSessionId).HasMaxLength(64);
            foreach (var property in e.Metadata.GetProperties())
                property.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
        });

        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(320).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PasswordHash).HasMaxLength(256).IsRequired();
            e.Property(x => x.DisplayName).HasMaxLength(120).IsRequired();
            e.Property(x => x.PhoneCountryCode).HasMaxLength(6);
            e.Property(x => x.PhoneNumber).HasMaxLength(20);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.OnboardingStage)
                .HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.SpellingHintStart)
                .HasConversion<string>().HasMaxLength(32);
            // ADR-141. On the users table rather than a table of their own: one
            // outstanding code per account, and a new column needs no fresh
            // GRANT to the runtime role on Neon, where a new table does (ADR-079).
            e.Property(x => x.EmailCodeHash).HasMaxLength(256);
            e.ToTable(t => t.HasCheckConstraint("CK_users_weekly_goal", "\"WeeklyGoalDays\" BETWEEN 1 AND 7"));

            e.HasMany(x => x.Interests)
                .WithOne().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.SkillLevels)
                .WithOne().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.LevelChanges)
                .WithOne().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Navigation(x => x.Interests).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Navigation(x => x.SkillLevels).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Navigation(x => x.LevelChanges).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        b.Entity<UserInterest>(e =>
        {
            e.ToTable("user_interests");
            e.HasKey(x => x.Id);
            // Length cap at the schema level, not only in a DTO validator.
            e.Property(x => x.Interest).HasMaxLength(40).IsRequired();
            e.HasIndex(x => new { x.UserId, x.Interest }).IsUnique();
        });

        b.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            // Redemption looks the token up by hash, so this must be indexed
            // and unique — two rows with the same hash would be ambiguous.
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.FamilyId });
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PasswordResetCode>(e =>
        {
            e.ToTable("password_reset_codes");
            e.HasKey(x => x.Id);
            // Argon2id, not SHA-256 — roughly 100 characters, not 44.
            e.Property(x => x.CodeHash).HasMaxLength(256).IsRequired();
            // Both the redemption and the retirement of older codes find rows
            // by user, newest first. Nothing ever looks a code up *by its
            // hash*, which is what lets the hash be a slow one.
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SkillLevel>(e =>
        {
            e.ToTable("user_skill_levels");
            e.HasKey(x => x.Id);
            e.Property(x => x.Skill).HasConversion<string>().HasMaxLength(16);
            // Nullable for SPELLING, which is measured but carries no CEFR
            // band (ADR-008).
            e.Property(x => x.UserSelectedLevel)
                .HasConversion<string?>().HasMaxLength(8);
            e.Property(x => x.SystemAssessedLevel)
                .HasConversion<string?>().HasMaxLength(8);
            e.Property(x => x.SpellingSupportMode)
                .HasConversion<string?>().HasMaxLength(16);
            e.HasIndex(x => new { x.UserId, x.Skill }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint(
                "ck_skill_levels_daily_target",
                "\"DailyTargetWords\" BETWEEN 5 AND 15"));
        });

        b.Entity<LevelChangeRecord>(e =>
        {
            e.ToTable("level_changes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Skill).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.PreviousLevel)
                .HasConversion<string?>().HasMaxLength(8);
            e.Property(x => x.NewLevel).HasConversion<string?>().HasMaxLength(8);
            e.Property(x => x.ChangeType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Reason).HasMaxLength(256);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        b.Entity<ActivityEvent>(e =>
        {
            e.ToTable("activity_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Skill).HasConversion<string?>().HasMaxLength(16);

            // The two questions the dashboard asks: what did this learner do,
            // and what happened across everyone in a window.
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.Type, x.CreatedAt });

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<FeedbackMessage>(e =>
        {
            e.ToTable("feedback_messages");
            e.HasKey(x => x.Id);

            // Long enough for someone to describe what actually happened, and
            // bounded so a single request cannot be a denial of service.
            e.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            e.Property(x => x.AppVersion).HasMaxLength(32);
            e.Property(x => x.Platform).HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Category).HasConversion<string?>().HasMaxLength(16);

            // The one query the Owner makes: unread first, newest first.
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.CreatedAt });

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AnalyticsEvent>(e =>
        {
            e.ToTable("analytics_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(48).IsRequired();
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(8);
            e.Property(x => x.Skill).HasConversion<string?>().HasMaxLength(16);
            e.Property(x => x.AppSessionId).HasMaxLength(64);
            e.Property(x => x.Result).HasMaxLength(16);
            e.Property(x => x.ContentLevel).HasMaxLength(8);
            e.Property(x => x.Screen).HasMaxLength(48);
            e.Property(x => x.AppVersion).HasMaxLength(32);
            e.Property(x => x.Platform).HasMaxLength(16);
            e.Property(x => x.PropsJson).HasColumnType("jsonb");

            // One event, one row, whoever repeats it (ADR-143). The default is
            // for the minutes between this migration and the deploy, when the
            // previous build is still inserting without one.
            e.Property(x => x.EventId).HasDefaultValueSql("gen_random_uuid()").ValueGeneratedNever();
            e.HasIndex(x => x.EventId).IsUnique();

            // A learner's timeline, and one event across everyone in a window.
            e.HasIndex(x => new { x.UserId, x.OccurredAt });
            e.HasIndex(x => new { x.Name, x.OccurredAt });
            e.HasIndex(x => x.SessionId);

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AdminNote>(e =>
        {
            e.ToTable("admin_notes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Body).HasMaxLength(2000).IsRequired();
            e.HasIndex(x => new { x.FeedbackId, x.CreatedAt });

            e.HasOne<FeedbackMessage>().WithMany()
                .HasForeignKey(x => x.FeedbackId).OnDelete(DeleteBehavior.Cascade);
            // The author is not cascaded: removing an admin must not erase
            // what they wrote about a learner's report.
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AdminInquiry>(e =>
        {
            e.ToTable("admin_inquiries");
            e.HasKey(x => x.Id);
            e.Property(x => x.Section).HasMaxLength(32).IsRequired();
            e.Property(x => x.Question).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Summary).HasMaxLength(2000);
            e.Property(x => x.InterpretedBy).HasMaxLength(8);
            e.Property(x => x.ResultJson).HasColumnType("jsonb");
            e.Property(x => x.FilterJson).HasColumnType("jsonb");
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.ParentId);

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });

        // A decision's metrics are a short list read and written whole with the
        // decision; a child table would be a join for every row of the log.
        var metricsConverter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<IReadOnlyList<MetricTarget>, string>(
            v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
            v => System.Text.Json.JsonSerializer.Deserialize<List<MetricTarget>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<MetricTarget>());
        var metricsComparer = new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<IReadOnlyList<MetricTarget>>(
            (a, c) => a!.SequenceEqual(c!),
            v => v.Aggregate(0, (h, m) => HashCode.Combine(h, m.GetHashCode())),
            v => v.ToList());

        b.Entity<ProductDecision>(e =>
        {
            e.ToTable("product_decisions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Area).HasMaxLength(32).IsRequired();
            e.Property(x => x.Problem).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Evidence).HasMaxLength(4000);
            e.Property(x => x.Hypothesis).HasMaxLength(4000);
            e.Property(x => x.Action).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Assignee).HasMaxLength(100);
            e.Property(x => x.ExpectedOutcome).HasMaxLength(2000);
            e.Property(x => x.Segment).HasMaxLength(64);
            e.Property(x => x.Metrics).HasColumnType("jsonb")
                .HasConversion(metricsConverter, metricsComparer);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Verdict).HasConversion<string?>().HasMaxLength(16);
            e.Property(x => x.ActualOutcome).HasMaxLength(4000);
            e.Property(x => x.EvaluationJson).HasColumnType("jsonb");
            e.Property(x => x.ReviewEvaluationJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.Status, x.ReviewOn });
            e.HasIndex(x => x.InquiryId);

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AdminInquiry>().WithMany()
                .HasForeignKey(x => x.InquiryId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<ProductChange>(e =>
        {
            e.ToTable("product_changes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(24).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Problem).HasMaxLength(4000);
            e.Property(x => x.Hypothesis).HasMaxLength(4000);
            e.Property(x => x.Version).HasMaxLength(64);
            e.Property(x => x.Segment).HasMaxLength(64);
            e.Property(x => x.ComparisonSegment).HasMaxLength(64);
            e.Property(x => x.Metrics).HasColumnType("jsonb")
                .HasConversion(metricsConverter, metricsComparer);
            e.Property(x => x.SideEffects).HasMaxLength(2000);
            e.Property(x => x.Result).HasMaxLength(4000);
            e.Property(x => x.Recommendation).HasMaxLength(2000);
            e.Property(x => x.Verdict).HasConversion<string?>().HasMaxLength(16);
            e.Property(x => x.EvaluationJson).HasColumnType("jsonb");
            e.HasIndex(x => x.ShippedOn);
            e.HasIndex(x => x.DecisionId);

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ProductDecision>().WithMany()
                .HasForeignKey(x => x.DecisionId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<AiConversation>(e =>
        {
            e.ToTable("ai_conversations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.AuthorId, x.UpdatedAt });

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AiMessage>(e =>
        {
            e.ToTable("ai_messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Role).HasMaxLength(16).IsRequired();
            e.Property(x => x.Content).HasMaxLength(20000).IsRequired();
            e.Property(x => x.SourcesJson).HasColumnType("jsonb");
            e.Property(x => x.AttachmentsJson).HasColumnType("jsonb");
            e.Property(x => x.Model).HasMaxLength(64);
            e.HasIndex(x => new { x.ConversationId, x.CreatedAt });

            e.HasOne<AiConversation>().WithMany()
                .HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AdminInquiry>().WithMany()
                .HasForeignKey(x => x.InquiryId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<AdminAuditEvent>(e =>
        {
            e.ToTable("admin_audit_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(48).IsRequired();
            e.Property(x => x.TargetId).HasMaxLength(64);
            e.Property(x => x.Detail).HasMaxLength(256);
            e.Property(x => x.ClientAddress).HasMaxLength(64);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.ActorId, x.CreatedAt });

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Word>(e =>
        {
            e.ToTable("words");
            e.HasKey(x => x.Id);
            e.Property(x => x.SenseId).HasMaxLength(64).IsRequired();
            e.Property(x => x.Text).HasMaxLength(128).IsRequired();
            e.Property(x => x.Meaning).HasMaxLength(256).IsRequired();
            e.Property(x => x.MeaningSource)
                .HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.MeaningCheck)
                .HasConversion<string?>().HasMaxLength(16);
            e.Property(x => x.DefinitionEn).HasMaxLength(1024);
            e.Property(x => x.PartOfSpeech).HasMaxLength(32);
            e.Property(x => x.CefrLevel).HasConversion<string>().HasMaxLength(8);
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.CurrentSkill)
                .HasConversion<string?>().HasMaxLength(16);

            // The duplicate rule lives in the schema, not only in code: one
            // learner may hold a given sense exactly once (ADR-012).
            //
            // Filtered on deletion (ADR-071): a learner who removes a word and
            // adds it again must get a genuinely new journey, and an unfiltered
            // index would refuse the second add for ever on the strength of a
            // row the learner believes is gone.
            e.HasIndex(x => new { x.UserId, x.SenseId })
                .IsUnique()
                .HasFilter("\"State\" <> 'Deleted'")
                .HasDatabaseName("IX_words_UserId_SenseId");

            // A deleted word is gone *for the learner* (ADR-071). Doing that
            // with a filter here rather than a `Where` at each call site is the
            // whole point: there are two dozen places that read words — five
            // skill sessions, the hub, the weekly review, eligibility scans —
            // and "remember to exclude deleted" would be wrong in one of them
            // within a month, which is a learner being tested on a word they
            // deleted. The Owner's analytics opt back in with
            // `IgnoreQueryFilters()`, deliberately and visibly.
            e.HasQueryFilter(x => x.State != WordState.Deleted);

            // Every session query filters on these three.
            e.HasIndex(x => new { x.UserId, x.State, x.CurrentSkill });

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

            e.HasMany(x => x.Skills)
                .WithOne().HasForeignKey(x => x.WordId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Events)
                .WithOne().HasForeignKey(x => x.WordId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Navigation(x => x.Skills).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Navigation(x => x.Events).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        b.Entity<WordSkillState>(e =>
        {
            e.ToTable("word_skill_states");
            e.HasKey(x => x.Id);
            e.Property(x => x.Skill).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            // Exactly five per word, one per skill.
            e.HasIndex(x => new { x.WordId, x.Skill }).IsUnique();
            // Eligibility scan: "which words are due for this skill now?"
            e.HasIndex(x => new { x.Skill, x.Status, x.AvailableAt });
        });

        b.Entity<WordEvent>(e =>
        {
            e.ToTable("word_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Skill).HasConversion<string?>().HasMaxLength(16);
            e.HasIndex(x => new { x.WordId, x.CreatedAt });
        });

        b.Entity<PlacementSession>(e =>
        {
            e.ToTable("placement_sessions");
            e.HasKey(x => x.Id);
            e.Property(x => x.CurrentItemId).HasMaxLength(64);
            e.HasIndex(x => new { x.UserId, x.IsComplete });
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Answers)
                .WithOne().HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Answers)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        b.Entity<PlacementAnswer>(e =>
        {
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(8);
            e.Property(x => x.Domain).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.AlsoEvidenceFor)
                .HasConversion<string?>().HasMaxLength(16);
            // The learner's own words. Generous but bounded — a spoken answer
            // transcript is longer than a typed one.
            e.Property(x => x.RawAnswer).HasMaxLength(4000);
            e.Property(x => x.EvaluationJson).HasMaxLength(4000);
            e.ToTable("placement_answers");
            e.HasKey(x => x.Id);
            e.Property(x => x.ItemId).HasMaxLength(64).IsRequired();
            e.Property(x => x.Skill).HasConversion<string>().HasMaxLength(16);
            // One answer per item per run — the engine never re-asks, and a
            // replay must not be able to add a second score.
            e.HasIndex(x => new { x.SessionId, x.ItemId }).IsUnique();
        });

        b.Entity<SkillSession>(e =>
        {
            e.ToTable("skill_sessions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Skill).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.LevelUsed).HasConversion<string>().HasMaxLength(8);
            e.Property(x => x.PromptVersion).HasMaxLength(64);
            e.Property(x => x.AiModel).HasMaxLength(64);
            e.Property(x => x.ContentTitle).HasMaxLength(200);
            // One entry per word of the passage, and passages are now sized
            // like the exam texts they stand in for — a C2 passage runs to
            // some 720 words, of which 350 or so are distinct. At roughly 70
            // characters an entry that is 25,000, so the old 20,000 ceiling
            // would have started truncating exactly at the top of the ladder
            // (ADR-066).
            e.Property(x => x.GlossaryJson).HasMaxLength(120000);
            // What the session is about, independent of its items — a
            // conversation has none (ADR-039).
            e.Property(x => x.WordIdsJson).HasMaxLength(2000);
            e.Property(x => x.UsedWordsJson).HasMaxLength(2000);
            e.HasIndex(x => new { x.UserId, x.Skill, x.IsComplete });

            // One open session per learner per skill, enforced by the database
            // rather than by a check-then-insert (ADR-063).
            //
            // "Starting a second session while one is open resumes rather than
            // forks" was already the rule, and StartAsync already looked for an
            // open session first — but a look followed by an insert is not
            // atomic, and two taps on a slow connection are simultaneous
            // enough. Measured: four concurrent starts produced four sessions
            // and four Gemini calls, 14,366 tokens where 3,679 was the whole
            // requirement. A double-tap billed four times.
            //
            // A filtered unique index is the only place that race can be
            // settled, because it is the only participant that sees all four
            // requests. Completed sessions are excluded: a learner has many of
            // those per skill, and only the open one is exclusive.
            e.HasIndex(x => new { x.UserId, x.Skill })
                .IsUnique()
                .HasFilter("\"IsComplete\" = false")
                .HasDatabaseName("ix_skill_sessions_one_open_per_skill");

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Items)
                .WithOne().HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Items)
                .UsePropertyAccessMode(PropertyAccessMode.Field);

            e.HasIndex(x => x.DailyMissionId);
            e.HasOne<DailyMission>().WithMany()
                .HasForeignKey(x => x.DailyMissionId).OnDelete(DeleteBehavior.SetNull);
            // Few rows carry one, so the index holds only those.
            e.HasIndex(x => x.NotificationId).HasFilter("\"NotificationId\" IS NOT NULL");
            e.HasOne<NotificationLog>().WithMany()
                .HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.SetNull);

            // Both are computed views over Items. Left alone, EF discovers them
            // as extra navigations and adds a second, shadow foreign key —
            // convention does not require a setter for a navigation property.
            e.Ignore(x => x.Queue);
            e.Ignore(x => x.CurrentItem);
        });

        b.Entity<SessionItem>(e =>
        {
            e.ToTable("session_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Prompt).HasMaxLength(2048);
            e.Property(x => x.CorrectAnswer).HasMaxLength(512);
            e.Property(x => x.Clue).HasMaxLength(1024);
            e.Property(x => x.ClueKind).HasConversion<string?>().HasMaxLength(24);
            e.Property(x => x.PromptKey).HasConversion<string?>().HasMaxLength(32);
            e.Property(x => x.InputMode).HasConversion<string?>().HasMaxLength(16);
            // The hint ladder: an ordered array, so it is stored as JSON.
            e.Property(x => x.HintsJson).HasColumnType("jsonb");
            e.Property(x => x.AudioText).HasMaxLength(4096);
            e.Property(x => x.LastAnswer).HasMaxLength(4000);
            e.HasIndex(x => new { x.SessionId, x.Position });
        });

        b.Entity<WordExposure>(e =>
        {
            e.ToTable("word_exposures");
            e.HasKey(x => x.Id);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(24);
            e.HasOne<Word>().WithMany()
                .HasForeignKey(x => x.WordId).OnDelete(DeleteBehavior.Cascade);

            // The rule, enforced by the database rather than by remembering to
            // check: one exposure per word per generating event. Application
            // code guards it too, but this is what makes a concurrent retry
            // safe (rule R8 — an inflated count can retire a word early).
            e.HasIndex(x => new { x.WordId, x.Source, x.SourceId }).IsUnique();
            e.HasIndex(x => x.SourceId);
        });

        b.Entity<WeeklyReview>(e =>
        {
            e.ToTable("weekly_reviews");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.IsComplete });
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Items)
                .WithOne().HasForeignKey(x => x.ReviewId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Items)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Ignore(x => x.Queue);
            e.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(16)
                .HasDefaultValue(ReviewPurpose.Weekly).HasSentinel(ReviewPurpose.Weekly);
            e.HasIndex(x => x.DailyMissionId);
            e.HasOne<DailyMission>().WithMany()
                .HasForeignKey(x => x.DailyMissionId).OnDelete(DeleteBehavior.SetNull);
            // Few rows carry one, so the index holds only those.
            e.HasIndex(x => x.NotificationId).HasFilter("\"NotificationId\" IS NOT NULL");
            e.HasOne<NotificationLog>().WithMany()
                .HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<WeeklyReviewItem>(e =>
        {
            e.ToTable("weekly_review_items");
            e.HasKey(x => x.Id);
            // A line of the film with a gap in it is a prompt too (ADR-146).
            e.Property(x => x.Prompt).HasMaxLength(512);
            e.Property(x => x.Context).HasMaxLength(512);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16)
                .HasDefaultValue(ReviewQuestionKind.Meaning).HasSentinel(ReviewQuestionKind.Meaning);
            e.Property(x => x.CorrectAnswer).HasMaxLength(512);
            e.HasIndex(x => new { x.ReviewId, x.Position });
            e.HasOne<Word>().WithMany()
                .HasForeignKey(x => x.WordId).OnDelete(DeleteBehavior.Cascade);
        });

        // ── The Daily Mission (ADR-145) ─────────────────────────────────────
        //
        // Beside the pipeline, never inside it: no table here is read by
        // eligibility, progression or archiving, and no column was added to
        // `words` or `word_skill_states` to hold any of this.
        b.Entity<AchievementDefinition>(e =>
        {
            e.ToTable("achievement_definitions");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(40);
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Metric).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.TitleAr).HasMaxLength(80);
            e.Property(x => x.TitleEn).HasMaxLength(80);
            e.Property(x => x.DescriptionAr).HasMaxLength(200);
            e.Property(x => x.DescriptionEn).HasMaxLength(200);
            e.HasData(AchievementSeed.Rows);
        });

        // The three unique indexes below are the promise that nothing is given
        // twice. The service looks first, so a learner never meets them.
        b.Entity<UserAchievement>(e =>
        {
            e.ToTable("user_achievements");
            e.HasKey(x => x.Id);
            e.Property(x => x.AchievementKey).HasMaxLength(40);
            e.HasIndex(x => new { x.UserId, x.AchievementKey }).IsUnique()
                .HasDatabaseName("ix_user_achievements_once");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AchievementDefinition>().WithMany()
                .HasForeignKey(x => x.AchievementKey).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<XpTransaction>(e =>
        {
            e.ToTable("xp_transactions", t => t.HasCheckConstraint("CK_xp_transactions_points", "\"Points\" > 0"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.SourceKey).HasMaxLength(100);
            e.Property(x => x.Campaign).HasMaxLength(40);
            e.HasIndex(x => new { x.UserId, x.SourceKey }).IsUnique()
                .HasDatabaseName("ix_xp_transactions_once");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RewardStep>(e =>
        {
            e.ToTable("reward_steps");
            e.HasKey(x => x.Id);
            e.Property(x => x.Track).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.RankKey).HasMaxLength(40);
            e.HasIndex(x => new { x.UserId, x.Track, x.RankKey }).IsUnique()
                .HasDatabaseName("ix_reward_steps_once");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RewardProfile>(e =>
        {
            e.ToTable("reward_profiles");
            e.HasKey(x => x.UserId);
            e.Property(x => x.UserId).ValueGeneratedNever();
            e.Property(x => x.Shield).HasMaxLength(40);
            e.Property(x => x.AvatarStage).HasMaxLength(40);
            e.HasOne<User>().WithOne().HasForeignKey<RewardProfile>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DailyMission>(e =>
        {
            e.ToTable("daily_missions");
            e.HasKey(x => x.Id);
            e.Property(x => x.MissionType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.ReinforcementMode).HasConversion<string?>().HasMaxLength(16);

            // One a day, settled by the database: the app asks on every open,
            // and two requests at once must find the same mission.
            e.HasIndex(x => new { x.UserId, x.MissionDate }).IsUnique()
                .HasDatabaseName("ix_daily_missions_one_per_day");
            e.HasIndex(x => x.MissionDate);

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<WeeklyFilm>().WithMany()
                .HasForeignKey(x => x.FilmId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Items)
                .WithOne().HasForeignKey(x => x.MissionId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Ignore(x => x.Counted);
            e.ToTable(t => t.HasCheckConstraint("CK_daily_missions_percentage",
                "\"CompletionPercentage\" BETWEEN 0 AND 100"));
        });

        b.Entity<DailyMissionItem>(e =>
        {
            e.ToTable("daily_mission_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Skill).HasConversion<string?>().HasMaxLength(16);
            e.Property(x => x.ItemType).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            // Nulls count as equal: a reinforcement word has no skill and the
            // film has no word, and neither may appear twice for that.
            e.HasIndex(x => new { x.MissionId, x.ItemType, x.WordId, x.Skill })
                .IsUnique().AreNullsDistinct(false);
            e.HasIndex(x => x.WordId);
            e.HasOne<Word>().WithMany()
                .HasForeignKey(x => x.WordId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SupplementalReviewSession>(e =>
        {
            e.ToTable("supplemental_review_sessions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => x.ReviewId).IsUnique();
            e.HasIndex(x => x.DailyMissionId);
            e.HasIndex(x => new { x.UserId, x.Status });
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<DailyMission>().WithMany()
                .HasForeignKey(x => x.DailyMissionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<WeeklyReview>().WithMany()
                .HasForeignKey(x => x.ReviewId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SupplementalReviewItem>(e =>
        {
            e.ToTable("supplemental_review_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.OriginalWordState).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.SelectedAnswer).HasMaxLength(512);
            e.HasIndex(x => new { x.ReviewSessionId, x.WordId, x.AttemptNumber }).IsUnique();
            e.HasIndex(x => x.WordId);
            e.HasOne<SupplementalReviewSession>().WithMany()
                .HasForeignKey(x => x.ReviewSessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Word>().WithMany()
                .HasForeignKey(x => x.WordId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<WordReinforcement>(e =>
        {
            e.ToTable("word_reinforcement_history");
            e.HasKey(x => x.Id);
            e.Property(x => x.ReinforcementMode).HasConversion<string?>().HasMaxLength(16);
            e.Property(x => x.SourceType).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            // One row per word per experience per mission: showing the same
            // passage twice is not reinforcing the word twice.
            e.HasIndex(x => new { x.DailyMissionId, x.WordId, x.SourceType }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.WordId, x.CooldownUntil });
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Word>().WithMany()
                .HasForeignKey(x => x.WordId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<DailyMission>().WithMany()
                .HasForeignKey(x => x.DailyMissionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<WeeklyFilm>(e =>
        {
            e.ToTable("weekly_films");
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(8);
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.AiModel).HasMaxLength(64);
            e.Property(x => x.PromptVersion).HasMaxLength(64);
            e.Property(x => x.ScriptJson).HasColumnType("jsonb");
            e.Property(x => x.QuestionsJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.UserId, x.CycleStart }).IsUnique()
                .HasDatabaseName("ix_weekly_films_one_per_week");
            // Finding the voices old enough to drop.
            e.HasIndex(x => x.CycleEnd).HasFilter("\"AudioPack\" IS NOT NULL");
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProductSetting>(e =>
        {
            e.ToTable("product_settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64);
            e.Property(x => x.ValueJson).HasColumnType("jsonb").IsRequired();
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UpdatedBy).OnDelete(DeleteBehavior.SetNull);
        });

        // ── Notifications (ADR-147) ─────────────────────────────────────────
        //
        // Read by nothing that decides anything about a word: deleting all of
        // it would cost a learner their reminders and none of their progress.
        b.Entity<NotificationPreferences>(e =>
        {
            e.ToTable("user_notification_preferences");
            e.HasKey(x => x.UserId);
            e.Property(x => x.PreferredTime).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.TimeZone).HasMaxLength(64).IsRequired();
            e.Ignore(x => x.Quiet);
            e.HasOne<User>().WithOne()
                .HasForeignKey<NotificationPreferences>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<NotificationCampaign>(e =>
        {
            e.ToTable("notification_campaigns");
            e.HasKey(x => x.Id);
            e.Property(x => x.CampaignName).HasMaxLength(64).IsRequired();
            e.Property(x => x.NotificationType).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Situation).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Language).HasMaxLength(2);
            e.Property(x => x.TitleTemplate).HasMaxLength(NotificationCampaign.MaxTitle).IsRequired();
            e.Property(x => x.BodyTemplate).HasMaxLength(NotificationCampaign.MaxBody).IsRequired();
            e.Property(x => x.DeepLink).HasMaxLength(64).IsRequired();
            e.HasIndex(x => new { x.CampaignName, x.Language }).IsUnique();
            e.HasData(NotificationSeed.Campaigns);
        });

        b.Entity<NotificationLog>(e =>
        {
            e.ToTable("notification_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.NotificationType).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Situation).HasConversion<string>().HasMaxLength(24);
            // Templates are bounded; a list of three words added to one is not
            // bounded by them.
            e.Property(x => x.Title).HasMaxLength(256).IsRequired();
            e.Property(x => x.Body).HasMaxLength(512).IsRequired();
            e.Property(x => x.DeepLink).HasMaxLength(64).IsRequired();
            e.Property(x => x.RelatedSkill).HasConversion<string?>().HasMaxLength(16);
            e.Property(x => x.DutyKey).HasMaxLength(64).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.FailureReason).HasMaxLength(48);

            // One duty, one notification — settled here and not by looking
            // first, because two phones of one learner ask at the same moment.
            e.HasIndex(x => new { x.UserId, x.DutyKey }).IsUnique()
                .HasFilter("\"Status\" NOT IN ('Cancelled', 'Failed')")
                .HasDatabaseName("ix_notification_logs_one_per_duty");
            e.HasIndex(x => new { x.UserId, x.ScheduledAt });
            e.HasIndex(x => new { x.UserId, x.OpenedAt }).HasFilter("\"OpenedAt\" IS NOT NULL");
            // Finding the ones whose time has come.
            e.HasIndex(x => x.ScheduledAt).HasFilter("\"Status\" = 'Scheduled'")
                .HasDatabaseName("ix_notification_logs_scheduled");

            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<NotificationCampaign>().WithMany()
                .HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Word>().WithMany()
                .HasForeignKey(x => x.RelatedWordId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<DailyMission>().WithMany()
                .HasForeignKey(x => x.DailyMissionId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<NotificationEvent>(e =>
        {
            e.ToTable("notification_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.EventType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.EventProperties).HasColumnType("jsonb");
            e.HasIndex(x => x.NotificationId);
            e.HasIndex(x => new { x.UserId, x.Timestamp });
            e.HasIndex(x => x.SubjectId).HasFilter("\"SubjectId\" IS NOT NULL");
            e.HasOne<NotificationLog>().WithMany()
                .HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LexiconEntry>(e =>
        {
            e.ToTable("lexicon_entries");
            e.HasKey(x => x.SenseId);
            e.Property(x => x.SenseId).HasMaxLength(64);
            e.Property(x => x.Text).HasMaxLength(128).IsRequired();
            e.Property(x => x.TextNormalized).HasMaxLength(128).IsRequired();
            e.Property(x => x.Lemma).HasMaxLength(128);
            e.Property(x => x.PartOfSpeech).HasMaxLength(32);
            e.Property(x => x.DefinitionEn).HasMaxLength(2048);
            e.Property(x => x.MeaningAr).HasMaxLength(512).IsRequired();
            e.Property(x => x.MeaningArNormalized).HasMaxLength(512).IsRequired();
            e.Property(x => x.CefrLevel).HasConversion<string?>().HasMaxLength(8);
            e.Property(x => x.SourceFlags).HasMaxLength(128);

            // Two dictionaries share this table (ADR-096). Every read filters
            // on the active edition, so the column is part of every index that
            // serves a lookup — without it the second edition doubles the rows
            // each prefix scan walks.
            e.Property(x => x.Edition).HasMaxLength(32).IsRequired()
                .HasDefaultValue(LexiconEditions.OewnAwn);
            e.HasIndex(x => new { x.Edition, x.TextNormalized })
                .HasDatabaseName("IX_lexicon_Edition_TextNormalized");

            // Prefix autocomplete: `bo` → `book`. text_pattern_ops makes
            // LIKE 'bo%' an index scan rather than a sequential scan.
            e.HasIndex(x => x.TextNormalized)
                .HasDatabaseName("ix_lexicon_text_prefix")
                .HasOperators("text_pattern_ops");
            e.HasIndex(x => new { x.TextNormalized, x.PartOfSpeech });
        });
    }
}
