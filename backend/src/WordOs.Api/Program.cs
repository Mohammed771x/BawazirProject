using Microsoft.AspNetCore.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using WordOs.Api.Admin;
using WordOs.Api.Missions;
using WordOs.Api.Progress;
using WordOs.Api.Reports;
using WordOs.Api.Rewards;
using WordOs.Api.Notifications;
using WordOs.Api.Endpoints;
using WordOs.Application.Abstractions;
using WordOs.Domain.Common;
using WordOs.Domain.Levels;
using WordOs.Domain.Placement;
using WordOs.Domain.Users;
using WordOs.Infrastructure.Ai;
using WordOs.Infrastructure.Email;
using WordOs.Infrastructure.Persistence;
using WordOs.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

// ── Configuration & secrets ──────────────────────────────────────────────────
//
// Nothing secret is in source or in appsettings.json. Locally these come from
// user-secrets (~/.microsoft/usersecrets/…, mode 600); in deployment from
// environment variables or a secret manager. A missing value is a startup
// failure, never a silent fallback.
var connectionString =
    builder.Configuration.GetConnectionString("WordOs")
    ?? throw new InvalidOperationException(
        $"""
         ConnectionStrings:WordOs is not configured (environment: {builder.Environment.EnvironmentName}).

         Locally: user-secrets are only loaded when ASPNETCORE_ENVIRONMENT=Development.
             export ASPNETCORE_ENVIRONMENT=Development
             dotnet user-secrets set "ConnectionStrings:WordOs" "..." --project src/WordOs.Api

         In deployment: set ConnectionStrings__WordOs as an environment variable
         or supply it from the secret manager.

         Startup fails deliberately rather than falling back to a default
         database — a silent fallback is how a service ends up writing to the
         wrong instance.
         """);

// ── Capacity ─────────────────────────────────────────────────────────────────
//
// What this process is allowed to consume, so that too many learners at once
// makes the service *slower* rather than broken (ADR-051). Every value is
// configurable, because the right number depends on the machine and on how
// many instances share the database (rule R3).
var capacity = builder.Configuration.GetSection(CapacityOptions.SectionName)
    .Get<CapacityOptions>() ?? new CapacityOptions();

builder.Services.AddSingleton(capacity);

// What the socket layer will hold. Left unbounded, a burst is accepted in full
// and then starves itself: every connection gets a sliver of the machine and
// none of them finish. A ceiling means the ones that got in are served
// properly, and the rest are refused at the door — which a client can retry.
builder.WebHost.ConfigureKestrel(options =>
{
    if (capacity.MaxConcurrentConnections > 0)
        options.Limits.MaxConcurrentConnections = capacity.MaxConcurrentConnections;

    // A transcript is a few hundred characters. Anything of this size is a
    // mistake or an attempt to make the server allocate on demand.
    options.Limits.MaxRequestBodySize = capacity.MaxRequestBodyBytes;
});

// The database is a shared, finite resource: PostgreSQL accepts a fixed number
// of connections and every instance of this service draws from the same pool.
// Left to its defaults, one instance claims up to 100 — the whole of a stock
// server — and the next connection anyone asks for, from any process, fails
// with `53300: remaining connection slots are reserved`. Measured at 200
// concurrent readers before this was set: the database ran out, and learners
// got a 500.
//
// A bounded pool moves that queue inside this process, where waiting is cheap
// and ordered, instead of letting it become an error at the far end.
var database = new Npgsql.NpgsqlConnectionStringBuilder(connectionString)
{
    MaxPoolSize = capacity.DatabaseConnections,
    // A connection that cannot be had is worth waiting a few seconds for; a
    // request that waits for ever is a thread held hostage.
    Timeout = capacity.DatabaseConnectionWaitSeconds,
    // Long enough for the heaviest report, short enough that a stuck query
    // does not hold a connection all day.
    CommandTimeout = capacity.DatabaseCommandTimeoutSeconds,
};

// ADR-137 holds PostgreSQL session locks across several commands. Neon's
// transaction pooler can assign each command to a different server session.
if (database.Host?.Split(',', StringSplitOptions.TrimEntries)
    .Select(address => address.Split(':', 2)[0]).Any(host =>
        host.EndsWith(".neon.tech", StringComparison.OrdinalIgnoreCase)
        && host.Split('.')[0].EndsWith("-pooler", StringComparison.OrdinalIgnoreCase)) == true)
{
    throw new InvalidOperationException(
        "ConnectionStrings:WordOs must use the direct Neon endpoint for session locks. "
        + "Copy the connection settings with Connection pooling turned off in Neon.");
}

var dataSource = database.ConnectionString;

// Pooled: a DbContext is created and thrown away on every request, and at a
// thousand learners that allocation is worth avoiding. The behaviour is
// identical — the same scoped lifetime, reset between uses.
builder.Services.AddDbContextPool<WordOsDbContext>(options =>
{
    options.UseNpgsql(dataSource, npgsql =>
        // A network blip, a failover, a restarted database: transient by
        // definition, and previously a 500 in the learner's face. Retried
        // here, where the retry is invisible and safe.
        npgsql.EnableRetryOnFailure(
            maxRetryCount: capacity.DatabaseRetries,
            maxRetryDelay: TimeSpan.FromSeconds(capacity.DatabaseRetryDelaySeconds),
            errorCodesToAdd: null));

    // Parameter values carry a learner's writing and their email, so they must
    // never reach a log — off in every environment, Development included
    // (docs/07-SECURITY.md §9).
    options.EnableSensitiveDataLogging(false);
    options.EnableDetailedErrors(builder.Environment.IsDevelopment());
});

// Validated on first use: a missing or short signing key stops the process
// rather than producing forgeable tokens.
builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
// Singleton because it remembers: a readiness check that woke the database on
// every probe was costing the whole month's compute allowance (ADR-077).
builder.Services.AddSingleton<ReadinessProbe>();
// Bound from configuration rather than constructed with its defaults —
// rule R3 says nothing tunable is hard-coded, and until now none of these
// values could actually be changed without a rebuild. The record's own
// defaults remain the documented production values, so an absent section
// behaves exactly as before.
builder.Services.AddSingleton(
    builder.Configuration.GetSection("WordOs").Get<WordOsConfiguration>()
    ?? new WordOsConfiguration());
// Bounded rather than unlimited: Argon2id costs 19 MiB and a core per
// verification, so an unthrottled sign-in queue is a way to exhaust the machine
// (ADR-051). A hash waits its turn; a wait too long becomes a "busy, try
// again", never a wrong-password answer.
builder.Services.AddSingleton<IPasswordHasher>(_ =>
    new ThrottledPasswordHasher(
        new Argon2PasswordHasher(),
        capacity.EffectivePasswordHashes,
        capacity.PasswordHashWaitSeconds));
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped<LevelEngine>();
builder.Services.AddSingleton<IFreeResponseScorer, HeuristicFreeResponseScorer>();
builder.Services.AddSingleton<PlacementEngine>();

// ── AI service ───────────────────────────────────────────────────────────────
//
// The backend is the only thing that talks to the Python service, and the
// Python service is the only thing that talks to Gemini. Neither the service
// token nor the Gemini key exists anywhere the Flutter client can reach.
builder.Services
    .AddOptions<AiServiceOptions>()
    .Bind(builder.Configuration.GetSection(AiServiceOptions.SectionName))
    .ValidateDataAnnotations();

builder.Services.AddHttpClient<HttpAiContentService>((provider, client) =>
{
    var aiOptions = provider
        .GetRequiredService<IOptions<AiServiceOptions>>().Value;
    client.BaseAddress = new Uri(aiOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(aiOptions.TimeoutSeconds);
});

// Registered through the resilient wrapper, never directly: a Gemini outage
// must degrade a session, not end it.
//
// The throttle is a singleton and the wrapper is not — the ceiling has to be
// shared by every request in the process, which is the whole point of it, while
// the decorator below it stays per-request as it always was (ADR-051).
builder.Services.AddSingleton(_ => new AiCallGate(
    capacity.ConcurrentAiCalls, capacity.AiCallWaitSeconds));

builder.Services.AddHttpContextAccessor();

// The timing layer goes next to the HTTP client, beneath the fallback, so it
// times the model rather than the rescue (ADR-125).
builder.Services.AddScoped<IAiContentService>(provider =>
    provider.GetRequiredService<AiCallGate>().Wrap(
        new ResilientAiContentService(
            new ObservedAiContentService(
                provider.GetRequiredService<HttpAiContentService>(),
                provider.GetRequiredService<IHttpContextAccessor>(),
                provider.GetRequiredService<IServiceScopeFactory>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<ObservedAiContentService>>()),
            provider.GetRequiredService<ILogger<ResilientAiContentService>>())));

// The admin area's interpreter (ADR-125). Its own client and a shorter
// timeout: an admin waiting on a question is better served by the rules'
// reading in a few seconds than by the model's in a minute.
builder.Services.AddHttpClient<IAdminInsightService, HttpAdminInsightService>((provider, client) =>
{
    var aiOptions = provider
        .GetRequiredService<IOptions<AiServiceOptions>>().Value;
    client.BaseAddress = new Uri(aiOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(Math.Min(aiOptions.TimeoutSeconds, 30));
});

// WordOS AI (ADR-133): one step per call, the backend runs the loop. Its
// model is on Groq's free tier, and a step may wait out the per-minute limit
// first, so the timeout is its own setting rather than the lessons' (ADR-134).
builder.Services.AddHttpClient<IAdminAgentService, HttpAdminAgentService>((provider, client) =>
{
    var aiOptions = provider
        .GetRequiredService<IOptions<AiServiceOptions>>().Value;
    var intel = provider.GetRequiredService<IOptions<AdminIntelOptions>>().Value;
    client.BaseAddress = new Uri(aiOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(intel.AgentStepTimeoutSeconds);
});

builder.Services.AddOptions<AdminIntelOptions>().BindConfiguration(AdminIntelOptions.SectionName)
    .Validate(o => o.Difficulty.Valid(), "Invalid difficulty thresholds, response baselines or weights.")
    .ValidateOnStart();

// Speaking's recorder (ADR-107): the same AI service and the same gate, a
// separate seam — a transcript is a draft for the learner, not an observation.
builder.Services.AddHttpClient<ISpeechTranscriber, HttpSpeechTranscriber>((provider, client) =>
{
    var aiOptions = provider
        .GetRequiredService<IOptions<AiServiceOptions>>().Value;
    client.BaseAddress = new Uri(aiOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(aiOptions.TimeoutSeconds);
});

builder.Services.AddHttpClient<ISpeechSynthesizer, HttpSpeechSynthesizer>((provider, client) =>
{
    var aiOptions = provider
        .GetRequiredService<IOptions<AiServiceOptions>>().Value;
    client.BaseAddress = new Uri(aiOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(aiOptions.TimeoutSeconds);
});

// ── The Daily Mission (ADR-145) and its weekly film (ADR-146) ────────────────
builder.Services.Configure<WeeklyFilmOptions>(
    builder.Configuration.GetSection(WeeklyFilmOptions.SectionName));
builder.Services.AddScoped<DailyMissionSettingsStore>();
builder.Services.AddScoped<DailyMissionService>();
builder.Services.Configure<StudentProgressOptions>(
    builder.Configuration.GetSection(StudentProgressOptions.SectionName));
builder.Services.AddSingleton<ProgressCache>();
builder.Services.AddScoped<StudentProgressService>();
builder.Services.AddScoped<RewardSettingsStore>();
builder.Services.AddScoped<RewardEvidence>();
builder.Services.AddScoped<RewardService>();
builder.Services.AddOptions<WeeklyReportOptions>().BindConfiguration("WeeklyReports")
    .Validate(o => Enum.IsDefined(o.ReportDay) && o.BatchSize > 0 && o.PollMinutes is > 0 and <= 1440
        && o.ReturnWindowDays is > 0 and <= 365 && TimeZoneInfo.TryFindSystemTimeZoneById(o.DefaultTimeZone, out _),
        "Invalid weekly report schedule, timezone or return window.").ValidateOnStart();
builder.Services.AddScoped<WeeklyReportService>();
if (!builder.Environment.IsEnvironment("Testing")) builder.Services.AddHostedService<WeeklyReportWorker>();
builder.Services.AddScoped<FilmProducer>();
// ── Notifications (ADR-147) ──────────────────────────────────────────────────
builder.Services.AddScoped<NotificationSettingsStore>();
builder.Services.AddScoped<NotificationAttribution>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddSingleton<FilmWorkshop>();
// Its own timeout: the screenplay may wait out one provider before another.
builder.Services.AddHttpClient<IFilmScriptWriter, HttpFilmScriptWriter>((provider, client) =>
{
    var aiOptions = provider
        .GetRequiredService<IOptions<AiServiceOptions>>().Value;
    var film = provider.GetRequiredService<IOptions<WeeklyFilmOptions>>().Value;
    client.BaseAddress = new Uri(aiOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(film.ScriptTimeoutSeconds);
});

// ── Email ────────────────────────────────────────────────────────────────────
//
// The only email WordOS sends is a password-reset code (ADR-078). Brevo when a
// key is configured; otherwise a stand-in that logs in development and fails
// loudly in production, because a missing key must not silently look like a
// learner who never checked their inbox.
builder.Services
    .AddOptions<EmailOptions>()
    .Bind(builder.Configuration.GetSection(EmailOptions.SectionName))
    .ValidateDataAnnotations();

var emailOptions = builder.Configuration.GetSection(EmailOptions.SectionName)
    .Get<EmailOptions>() ?? new EmailOptions();

if (emailOptions.IsConfigured)
{
    builder.Services.AddHttpClient<IEmailSender, BrevoEmailSender>(
        (provider, client) =>
        {
            var configured = provider
                .GetRequiredService<IOptions<EmailOptions>>().Value;
            client.BaseAddress = new Uri(configured.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(configured.TimeoutSeconds);
            client.DefaultRequestHeaders.Add("api-key", configured.ApiKey);
            client.DefaultRequestHeaders.Add("accept", "application/json");
        });
}
else
{
    var isDevelopment = builder.Environment.IsDevelopment();
    builder.Services.AddSingleton<IEmailSender>(provider =>
        new UnconfiguredEmailSender(
            isDevelopment,
            provider.GetRequiredService<ILogger<UnconfiguredEmailSender>>()));
}

// ── Authentication ───────────────────────────────────────────────────────────
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var signingKey = jwtSection["SigningKey"]
    ?? throw new InvalidOperationException(
        "Jwt:SigningKey is not configured. Generate one with " +
        "`openssl rand -base64 48` and store it in user-secrets or the " +
        "environment. It must never be committed.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            // Every one of these is checked. Skipping any of them is how a
            // token from another environment ends up being accepted.
            ValidateIssuer = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwtSection["Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey =
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            // Default is five minutes, which would keep expired tokens working.
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.OwnerOnly, policy =>
        policy.RequireRole(nameof(UserRole.Owner)))
    // The admin website (ADR-125): the Owner, and an Analyst who reads every
    // figure but no learner's contact details.
    .AddPolicy(Policies.AdminArea, policy =>
        policy.RequireRole(nameof(UserRole.Owner), nameof(UserRole.Analyst)));

// ── Rate limiting (docs/07-SECURITY.md §6) ───────────────────────────────────
//
// The budgets are configuration, not constants (rule R3): a local run that
// registers a dozen throwaway learners must not need the production limit
// relaxed in code. The defaults below ARE the production values — an
// environment that wants something looser has to say so explicitly, so nothing
// is quietly weakened by omission.
var limits = builder.Configuration.GetSection(RateLimitOptions.SectionName)
    .Get<RateLimitOptions>() ?? new RateLimitOptions();

// Budgets keyed on what only a handler knows — the account a sign-in is for,
// the learner whose meaning is about to cost a model call (ADR-137).
builder.Services.AddSingleton(_ => new AttemptLimiter(limits));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Every refusal says who it thought the caller was and which address
    // headers arrived. That is how the right `ClientAddressHeader` is found on
    // a new platform — and how a limit keyed on the wrong thing shows itself,
    // as it did on Render, where every learner was the proxy (ADR-106).
    options.OnRejected = (rejected, _) =>
    {
        var context = rejected.HttpContext;
        context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("WordOs.RateLimit")
            .LogWarning(
                "Rate limit refused {Method} {Path} for {Client} ({Headers})",
                context.Request.Method,
                context.Request.Path,
                ClientAddress.Of(context, limits.ClientAddressHeader, limits.ClientAddressEntry),
                ClientAddress.Describe(context));

        // The same error shape as every other refusal, and the wait, when the
        // limiter knows it (ADR-137). It used to be an empty 429, the one
        // error in the API a client could not read a code from.
        if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
        }

        return new ValueTask(context.Response.WriteAsJsonAsync(new
        {
            error = new
            {
                code = "RATE_LIMITED",
                message = "Too many requests. Please wait a moment and try again.",
            },
        }));
    };

    // Authentication is the credential-stuffing surface, so it is partitioned
    // by IP rather than by user — an attacker trying many accounts would
    // otherwise get a fresh budget for each one.
    options.AddPolicy(RateLimitPolicies.Authentication, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            ClientAddress.Of(context, limits.ClientAddressHeader, limits.ClientAddressEntry),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.AuthenticationPermits,
                Window = TimeSpan.FromMinutes(limits.AuthenticationWindowMinutes),
            }));

    // Refreshing is not signing in (ADR-137): there is no password to guess,
    // and every learner does it four times an hour. Its own budget, per
    // address, wide enough for a classroom behind one school address.
    options.AddPolicy(RateLimitPolicies.Refresh, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            ClientAddress.Of(context, limits.ClientAddressHeader, limits.ClientAddressEntry),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.RefreshPermits,
                Window = TimeSpan.FromMinutes(limits.RefreshWindowMinutes),
            }));

    // Lookup fires on every keystroke, so the budget is generous but bounded.
    options.AddPolicy(RateLimitPolicies.Lookup, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            PartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.LookupPermitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
            }));

    // Anything that will cost an AI call.
    options.AddPolicy(RateLimitPolicies.Expensive, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            PartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.ExpensivePermitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
            }));

    options.AddPolicy(RateLimitPolicies.Voice, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            PartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.VoicePermitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
            }));

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
        context => RateLimitPartition.GetFixedWindowLimiter(
            PartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.GlobalPermitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
            }));

    string PartitionKey(HttpContext context) =>
        context.User.UserId()?.ToString()
        ?? ClientAddress.Of(context, limits.ClientAddressHeader, limits.ClientAddressEntry);
});

// ── CORS ─────────────────────────────────────────────────────────────────────
//
// Closed by default. The client is a mobile app, which is not subject to CORS
// at all; an origin is allowed only when one is explicitly configured, and
// never `AllowAnyOrigin` together with credentials (docs/07-SECURITY.md §11).
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length == 0) return;
        policy.WithOrigins(allowedOrigins)
            .AllowCredentials()
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            .WithHeaders("Authorization", "Content-Type",
                RequestOrigin.SessionHeader, RequestOrigin.VersionHeader, RequestOrigin.PlatformHeader,
                RequestOrigin.UtcOffsetHeader);
    }));

builder.Services.AddProblemDetails();

var app = builder.Build();

// The schema is deliberately NOT migrated here (ADR-062).
//
// Tried, and the database refused it — correctly. This service connects as
// `wordos_app`, which holds no DDL rights at all; owning the schema is
// `wordos_migrator`'s job and nothing else's (docs/07-SECURITY.md §10). Making
// startup migration work would mean handing the running service a credential
// that can drop every table, to save a command that is run once per release.
//
// Migrations are applied from a developer's machine before the deploy:
//
//     ConnectionStrings__WordOs="…migrator…" dotnet ef database update \
//       --project src/WordOs.Infrastructure --startup-project src/WordOs.Api
//
// See docs/09-DEPLOYMENT.md.

// A malformed query or route value is the caller's mistake, not the server's.
// ASP.NET raises it as an exception *after* the endpoint filter chain, so
// without this every `?days=abc` — anything typed into a numeric field, or any
// stale link — answered 500 and was logged as a server fault.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    ExceptionHandler = async context =>
    {
        var feature = context.Features.Get<IExceptionHandlerFeature>();

        var (status, code, message) = feature?.Error switch
        {
            BadHttpRequestException => (
                StatusCodes.Status400BadRequest,
                "INVALID_PARAMETER",
                "One of the values in that request could not be read."),
            // Overload, not failure: the work was never attempted, so the
            // honest answer is "ask again shortly" rather than a wrong-password
            // or a generic fault (ADR-051).
            PasswordHashingBusyException => (
                StatusCodes.Status503ServiceUnavailable,
                "SERVER_BUSY",
                "The server is busy right now. Try again in a moment."),
            AiCapacityException => (
                StatusCodes.Status503ServiceUnavailable,
                "AI_BUSY",
                "The lesson service is busy right now. Try again in a moment."),
            _ => (
                StatusCodes.Status500InternalServerError,
                "INTERNAL_ERROR",
                // Deliberately says nothing about what failed: the details are
                // in the log, where an attacker cannot read them
                // (docs/07-SECURITY.md §8).
                "Something went wrong. Please try again."),
        };

        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(
            new { error = new { code, message } });
    },
});

// HSTS and HTTPS redirection outside development, where the local backend runs
// on plain loopback.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors();
// Which app session, version and platform a request belongs to, for the events
// it writes (ADR-143).
RequestOrigin.Use(app);
app.UseAuthentication();
app.UseAuthorization();

// After authentication, deliberately. The per-user policies partition on the
// caller's id, and before this point `context.User` is still anonymous — so
// running the limiter first silently turns every per-user budget into a
// per-IP one, and a school or office behind one NAT would share a single
// learner's allowance. The authentication policy is IP-partitioned by design
// and is unaffected by the move.
app.UseRateLimiter();

// Liveness does not touch the database; readiness does. Keeping them separate
// means "the app is up" and "the app can serve" stay distinguishable.
//
// **This is the one to point a keep-alive at.** It is free: no connection, no
// query, and so nothing that forbids a serverless database to suspend itself
// (ADR-077).
app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));

// ── The admin website (ADR-125) ──────────────────────────────────────────────
//
// Built from `admin-web/` into `wwwroot/admin` by the Dockerfile and served
// from here: same origin as the API, so no CORS rule and no second
// deployment. Static files only — every byte of data it shows still comes
// through `/api/admin/intel`, which checks the role on every request. A build
// without the folder (local `dotnet run`, tests) simply has no site.
var adminRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "admin");
if (Directory.Exists(adminRoot))
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/admin"))
        {
            var headers = context.Response.Headers;
            // An admin page holds every learner's history: no framing, no
            // sniffing, no referrer, scripts only from here, fonts only from
            // Google's, and the API on this same origin.
            headers["Content-Security-Policy"] =
                "default-src 'self'; script-src 'self'; style-src 'self' https://fonts.googleapis.com 'unsafe-inline'; " +
                "font-src https://fonts.gstatic.com; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'";
            headers["X-Frame-Options"] = "DENY";
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Robots-Tag"] = "noindex, nofollow";
        }
        await next();
    });

    app.UseStaticFiles();
    // A deep link — /admin/users/{id} — is the site's own route, not a file.
    app.MapFallbackToFile("/admin/{*path:nonfile}", "admin/index.html");
}

app.MapGet("/health/ready", async (
    WordOsDbContext db, AiCallGate gate, ReadinessProbe readiness,
    CancellationToken ct) =>
{
    // Throttled, not skipped: the database is really asked, just not once per
    // probe. `databaseCheckedSecondsAgo` is how stale the answer is allowed to
    // be, and saying so is the price of the saving (ADR-077).
    var result = await readiness.CheckAsync(db.Database.CanConnectAsync, ct);

    return result.DatabaseReachable
        // How much headroom is left, so a load balancer or a person watching a
        // dashboard can see saturation coming instead of discovering it from
        // the learners (ADR-051).
        ? Results.Ok(new
        {
            status = "ok",
            database = "connected",
            databaseCheckedSecondsAgo = result.CheckedSecondsAgo,
            aiSlotsFree = gate.Available,
        })
        // No exception detail: a probe must not disclose the host, the database
        // name or the credentials.
        : Results.Problem(
            title: "Database unavailable",
            statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.MapAuthEndpoints();
app.MapPasswordResetEndpoints();
app.MapAccountEndpoints();
app.MapOnboardingEndpoints();
app.MapSettingsEndpoints();
app.MapHubEndpoints();
app.MapNotificationEndpoints();
app.MapPlacementEndpoints();
app.MapSessionEndpoints();
app.MapWeeklyReviewEndpoints();
app.MapWordEndpoints();
app.MapAdminEndpoints();
app.MapFeedbackEndpoints();
app.MapEventEndpoints();
app.MapAdminIntelEndpoints();
app.MapAdminProductEndpoints();
app.MapAdminAgentEndpoints();
app.MapAdminMissionEndpoints();
app.MapAdminNotificationEndpoints();
app.MapSpeechEndpoints();
app.MapDailyMissionEndpoints();
app.MapProgressEndpoints();
app.MapWeeklyReports();
app.MapRewardEndpoints();
app.MapAdminRewardEndpoints();

app.Run();

/// <summary>Exposed so the integration tests can drive the real app.</summary>
public partial class Program;
