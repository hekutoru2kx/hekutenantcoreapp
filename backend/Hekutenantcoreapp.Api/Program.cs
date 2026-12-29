using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Application.Services;
using Hekutenantcoreapp.Domain.Interfaces;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Security.Claims;
using Hekutenantcoreapp.Infrastructure.Email;
using Hekutenantcoreapp.Infrastructure.Repositories;
using Hekutenantcoreapp.Infrastructure.BackgroundServices;
using Hekutenantcoreapp.Infrastructure.Content;
using Hekutenantcoreapp.Api.ContentAccess;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Catalogs;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Models;
using Hekutenantcoreapp.Infrastructure.Household;
using Hekutenantcoreapp.Infrastructure.Logging;
using Serilog;
using Serilog.Events;

// Bootstrap logger: active only while the host is being built, so a failure during configuration
// (e.g. a bad connection string) is still captured somewhere. Replaced by the fully-configured
// Serilog pipeline below once the DI container exists.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateBootstrapLogger();

var builder = WebApplication.CreateBuilder(args);

// Logging foundation — see Hekutenantcoreapp.Infrastructure/Logging. CategoryLevelSwitches is the
// live, SuperAdmin-adjustable minimum level per LogCategory (Http/Database/Security/Integration/
// Business/System); ICategoryLogger is what the rest of the app calls to emit a categorized line.
// Gating happens inside CategoryLogger itself, before anything reaches Serilog's pipeline — so the
// pipeline's own MinimumLevel below must stay permissive (Verbose) for categorized events to ever
// have a chance; framework/library noise that never goes through ICategoryLogger is governed by
// the Override rules instead.
var categoryLevelSwitches = new CategoryLevelSwitches();
builder.Services.AddSingleton(categoryLevelSwitches);
builder.Services.AddSingleton<ICategoryLogger, CategoryLogger>();
builder.Services.AddSingleton<RequestContextEnricher>();

builder.Host.UseSerilog((context, services, loggerConfig) =>
{
    loggerConfig
        .MinimumLevel.Verbose()
        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
        .MinimumLevel.Override("Hekutenantcoreapp", LogEventLevel.Information)
        .Enrich.FromLogContext()
        .Enrich.With(services.GetRequiredService<RequestContextEnricher>())
        .Destructure.With<SensitiveDataDestructuringPolicy>()
        .WriteTo.Console()
        .WriteTo.File(
            Path.Combine(AppContext.BaseDirectory, "Logs", "hekutenantcoreapp-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 30)
        // Primary, queryable, tenant-filterable sink — never the only sink (see file/console
        // above): if Postgres itself is the thing that's down, those two still capture events.
        .WriteTo.SystemLogPostgres(context.Configuration.GetConnectionString("DefaultConnection")!);
});

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngularDev", policy =>
    {
        policy.WithOrigins("http://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

//Localization
var supportedCultures = new[] { "en", "es" };
var localizationOptions = new RequestLocalizationOptions()
    .SetDefaultCulture("en")
    .AddSupportedCultures(supportedCultures)
    .AddSupportedUICultures(supportedCultures);

builder.Services.AddLocalization();

// Database
builder.Services.AddDbContext<HekutenantcoreappDbContext>((serviceProvider, options) =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"));
    options.AddInterceptors(new QueryLoggingInterceptor(
        serviceProvider.GetRequiredService<ICategoryLogger>(),
        serviceProvider.GetRequiredService<IHostEnvironment>()));
    options.AddInterceptors(ActivatorUtilities.CreateInstance<SaveErrorInterceptor>(serviceProvider));
});

// Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
    .AddEntityFrameworkStores<HekutenantcoreappDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<LocalizedIdentityErrorDescriber>();

//User Config
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IDeviceSessionService, DeviceSessionService>();

//Email Service
// Requests only queue emails (outbox_emails table); EmailOutboxHostedService sends them.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<EmailBodyProtector>();
builder.Services.AddSingleton<EmailOutboxSignal>();
builder.Services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
builder.Services.AddScoped<IEmailService, OutboxEmailService>();
builder.Services.AddScoped<EmailOutboxProcessor>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddHostedService<EmailOutboxHostedService>();
builder.Services.AddScoped<EmailTemplates>();

// DI registrations
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserManagementService, UserManagementService>();
builder.Services.AddScoped<IUserManagementRepository, UserManagementRepository>();
builder.Services.AddScoped<IRoleManagementService, RoleManagementService>();
builder.Services.AddScoped<IRoleManagementRepository, RoleManagementRepository>();
builder.Services.AddScoped<IGoogleTokenValidator, GoogleTokenValidator>();

//Accessor for HttpContext to get the current user in DbContext
builder.Services.AddHttpContextAccessor();

//Geography Service and Repository
builder.Services.AddScoped<IGeographyService, GeographyService>();
builder.Services.AddScoped<IGeographyRepository, GeographyRepository>();
//Person Service and Repository
builder.Services.AddScoped<IPersonService, PersonService>();
builder.Services.AddScoped<IPersonRepository, PersonRepository>();
//Household module (home ledger); shown only when Modules:Household is true, see OptionalModuleCatalog
builder.Services.AddHousehold();
//Tenant Service and Repository
builder.Services.AddScoped<ITenantService, TenantService>();
builder.Services.AddScoped<ITenantRepository, TenantRepository>();
builder.Services.AddScoped<ITenantMembershipRepository, TenantMembershipRepository>();
builder.Services.AddScoped<IUserTenantRoleRepository, UserTenantRoleRepository>();
//Employee Service and Repository
builder.Services.AddScoped<IEmployeeService, EmployeeService>();
builder.Services.AddScoped<IEmployeeRepository, EmployeeRepository>();
//Tenant Role Service and Repository (tenant-scoped role catalog)
builder.Services.AddScoped<ITenantRoleService, TenantRoleService>();
builder.Services.AddScoped<ITenantRoleRepository, TenantRoleRepository>();
//Generic content-translation repository (LocalizedText) — reusable across any entity/field
builder.Services.AddScoped<ILocalizedTextRepository, LocalizedTextRepository>();
//Multi-tenant settings (SuperAdmin-only, singleton settings row) — drives AuthService's tenant resolution
builder.Services.AddScoped<IMultiTenantSettingsService, MultiTenantSettingsService>();
builder.Services.AddScoped<IMultiTenantSettingsRepository, MultiTenantSettingsRepository>();
//App-wide admin settings (singleton settings row) — e.g. require-email-confirmation
builder.Services.AddScoped<IAppSettingsService, AppSettingsService>();
builder.Services.AddScoped<IAppSettingsRepository, AppSettingsRepository>();
//Logging settings (SuperAdmin-only, six category rows + one retention row) + its refresh/retention-sweep hosted service
builder.Services.AddScoped<ILoggingSettingsService, LoggingSettingsService>();
builder.Services.AddScoped<ILoggingSettingsRepository, LoggingSettingsRepository>();
builder.Services.AddHostedService<LoggingSettingsRefreshHostedService>();
//System log viewer (SuperAdmin-only, reads system_logs directly — gated by LoggingSettingsPermission.Read)
builder.Services.AddScoped<ISystemLogsService, SystemLogsService>();
builder.Services.AddScoped<ISystemLogsRepository, SystemLogsRepository>();

// Content / attachments — generic polymorphic layer (ContentItem/StoredFile are ITenantScoped,
// so tenant isolation is automatic). Provider defaults to LocalDisk so a fresh clone works with
// no Azure account; set ContentStorage:Provider = "AzureBlob" + the connection string/container
// to use a real account. TenantContentPartitionResolver resolves the caller's current tenant to
// its Tenant.StoragePrefix — the only DI difference from hekucoreapp/ludemia's "global" stub.
builder.Services.AddScoped<IContentService, ContentService>();
builder.Services.AddScoped<IContentRepository, ContentRepository>();
builder.Services.AddScoped<IContentPartitionResolver, TenantContentPartitionResolver>();
builder.Services.AddScoped<IContentAccessPolicy, PersonContentAccessPolicy>();
if (string.Equals(builder.Configuration["ContentStorage:Provider"], "AzureBlob", StringComparison.OrdinalIgnoreCase))
{
    // One client for the app's lifetime (thread-safe, reuses its HTTP pipeline); the storage
    // class itself stays scoped because its partition resolver is per-tenant.
    builder.Services.AddSingleton(sp => AzureBlobContentStorage.CreateContainerClient(sp.GetRequiredService<IConfiguration>()));
    builder.Services.AddScoped<IContentStorage, AzureBlobContentStorage>();
}
else
    builder.Services.AddScoped<IContentStorage, LocalDiskContentStorage>();
//Export safety cap (shared by every repository's unpaged GetAllXAsync) — null/<=0 is unlimited
builder.Services.AddSingleton(new ExportSettings(builder.Configuration.GetValue<int?>("ExportMaxRows")));

// JWT Authentication
var jwtKey = builder.Configuration["Jwt:Key"]!;
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
    };
});

// Policy-based authorization, generated from PermissionCatalog's registered modules
builder.Services.AddAuthorization(options =>
{
    foreach (var (module, enumType) in PermissionCatalog.Modules)
        foreach (var action in Enum.GetNames(enumType))
            options.AddPolicy($"{module}.{action}", policy => policy.RequireClaim(module, action));
});

// GET /health: anonymous, plain "Healthy"/"Unhealthy" body (no details leak). 200 only when the
// database answers; otherwise 503. Meant for App Service's Health check feature and the CI
// post-deploy smoke test.
builder.Services.AddHealthChecks()
    // A real query, not just a connection: Supabase pauses a free project after about a week without
    // queries, so an external daily call to /health also keeps the database awake.
    .AddDbContextCheck<HekutenantcoreappDbContext>("database", customTestQuery: async (db, cancellationToken) =>
    {
        await db.Users.AnyAsync(cancellationToken);
        return true;
    });

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseMiddleware<Hekutenantcoreapp.Api.Middleware.HttpRequestLoggingMiddleware>();

app.UseRequestLocalization(localizationOptions);
app.UseCors("AllowAngularDev");
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<Hekutenantcoreapp.Api.Middleware.UserLanguageMiddleware>();
app.UseMiddleware<Hekutenantcoreapp.Api.Middleware.ActiveUserMiddleware>();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapHealthChecks(Hekutenantcoreapp.Api.HealthCheckEndpoint.Path).AllowAnonymous();
// SPA fallback: any route not matched by an API controller or a static file is a
// client-side Angular route (login, register, tenant-picker, admin/*, ...) — serve
// index.html and let the Angular router take over, instead of 404ing.
app.MapFallbackToFile("index.html");

using (var scope = app.Services.CreateScope())
{
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var db = scope.ServiceProvider.GetRequiredService<HekutenantcoreappDbContext>();

    // Reportable enum lookup tables (genders, document_types, ...) — always run first since
    // Person/Tenant/TenantMembership rows below are FK'd to these.
    await EnumLookupSeeder.SeedAllAsync(db);

    // Multi-tenant settings singleton row (seeded with both flags off, no default tenant) —
    // read/updated by the SuperAdmin-only admin page and consulted by AuthService at login.
    await MultiTenantSettingsSeeder.SeedAsync(db);

    // App-wide settings singleton row (require-email-confirmation off by default).
    await AppSettingsSeeder.SeedAsync(db);

    // Logging category rows (one per LogCategory, sensible default minimum levels) + the
    // retention singleton — read/updated by the SuperAdmin-only admin page and polled live by
    // LoggingSettingsRefreshHostedService.
    await LoggingSettingsSeeder.SeedAsync(db);

    // Bulk-load reference geography (countries/states/cities) from the shipped CSVs on a
    // fresh database. No-ops once each table is populated.
    await GeographySeeder.SeedAsync(db);

    // SuperAdmin: global, platform-wide role (manages tenants themselves, role definitions,
    // system-wide user administration). Always has every registered permission, so it can
    // never lock itself out of a module after that module switches from role to policy checks.
    if (!await roleManager.RoleExistsAsync("SuperAdmin"))
        await roleManager.CreateAsync(new IdentityRole("SuperAdmin"));

    var superAdminRole = await roleManager.FindByNameAsync("SuperAdmin");
    if (superAdminRole != null)
    {
        var superAdminClaims = await roleManager.GetClaimsAsync(superAdminRole);
        foreach (var (module, enumType) in PermissionCatalog.Modules)
            foreach (var action in Enum.GetNames(enumType))
                if (!superAdminClaims.Any(c => c.Type == module && c.Value == action))
                    await roleManager.AddClaimAsync(superAdminRole, new Claim(module, action));
    }

    // Admin: repurposed as the per-tenant catalog role, assigned via UserTenantRole rather
    // than the global AspNetUserRoles. Gets every tenant-operational permission except the
    // ones that manage shared/global catalogs — those stay SuperAdmin-exclusive so a tenant
    // Admin can never reach outside its own tenant (e.g. deactivate another tenant's users).
    if (!await roleManager.RoleExistsAsync("Admin"))
        await roleManager.CreateAsync(new IdentityRole("Admin"));

    var adminRole = await roleManager.FindByNameAsync("Admin");
    if (adminRole != null)
    {
        var globalOnlyModules = new[] { nameof(TenantsPermission), nameof(RolesPermission), nameof(UserManagementPermission), nameof(MultiTenantSettingsPermission), nameof(LoggingSettingsPermission) };

        var adminClaims = await roleManager.GetClaimsAsync(adminRole);

        // Strip any global-only claims that were granted before this split existed (or added
        // manually since) — the sync below only ever adds tenant-operational claims, so stray
        // global claims would otherwise survive forever.
        foreach (var claim in adminClaims.Where(c => globalOnlyModules.Contains(c.Type)))
            await roleManager.RemoveClaimAsync(adminRole, claim);

        foreach (var (module, enumType) in PermissionCatalog.Modules)
        {
            if (globalOnlyModules.Contains(module)) continue;

            foreach (var action in Enum.GetNames(enumType))
            {
                if (!adminClaims.Any(c => c.Type == module && c.Value == action))
                    await roleManager.AddClaimAsync(adminRole, new Claim(module, action));
            }
        }
    }

    var bootstrapEmail = builder.Configuration["BootstrapAdminEmail"];

    // First run against an empty database: create the bootstrap admin account so there is
    // a first way in. Guarded on AspNetUsers being *entirely empty* — never merely "no
    // active SuperAdmin" — so it can never fire on an established install. The break-glass
    // and default-tenant blocks below then promote this user (SuperAdmin + default-tenant
    // membership + tenant-scoped Admin) in the same startup pass.
    if (!string.IsNullOrEmpty(bootstrapEmail) && !await userManager.Users.AnyAsync())
    {
        var configuredPassword = builder.Configuration["BootstrapAdminPassword"];
        var password = string.IsNullOrEmpty(configuredPassword) ? GenerateBootstrapPassword() : configuredPassword;

        var createdUser = new ApplicationUser
        {
            Email = bootstrapEmail,
            UserName = bootstrapEmail,
            EmailConfirmed = true,
            MustChangePassword = true,
            IsActive = true
        };

        var createResult = await userManager.CreateAsync(createdUser, password);
        if (createResult.Succeeded)
        {
            if (string.IsNullOrEmpty(configuredPassword))
                // Deliberately Console.WriteLine, not app.Logger — the generated password must
                // never enter the structured logging pipeline (console/file/DB sinks), since that
                // persists and gets queried later. This is the one-time console line an operator
                // watching startup sees; it is not retained anywhere logging is.
                Console.WriteLine(
                    $"Created bootstrap admin {bootstrapEmail} on the empty database. Temporary password: {password} — sign in and change it now (this is printed only once, and is not logged).");
            else
                app.Logger.LogWarning(
                    "Created bootstrap admin {Email} on the empty database using the configured BootstrapAdminPassword — sign in and change it now.",
                    bootstrapEmail);
        }
        else
        {
            app.Logger.LogWarning(
                "Could not create bootstrap admin {Email}: {Errors}",
                bootstrapEmail, string.Join(", ", createResult.Errors.Select(e => e.Description)));
        }
    }

    // Break-glass recovery: if SuperAdmin has no members (e.g. it was just created above,
    // or the last one was removed), restore a known bootstrap admin so the app can never
    // become unmanageable.
    ApplicationUser? bootstrapUser = string.IsNullOrEmpty(bootstrapEmail) ? null : await userManager.FindByEmailAsync(bootstrapEmail);

    if (superAdminRole != null && bootstrapUser != null)
    {
        var superAdminUsers = await userManager.GetUsersInRoleAsync("SuperAdmin");
        if (superAdminUsers.Count == 0)
            await userManager.AddToRoleAsync(bootstrapUser, "SuperAdmin");
    }

    // Default tenant: create-if-missing, and give the bootstrap SuperAdmin a real home
    // (membership + tenant-scoped Admin role) so they land somewhere on first use instead
    // of only holding platform-wide powers with nothing to click into.
    var defaultTenantName = builder.Configuration["DefaultTenantName"];
    if (!string.IsNullOrEmpty(defaultTenantName))
    {
        var defaultTenant = await db.Tenants.FirstOrDefaultAsync(t => t.Name == defaultTenantName);
        if (defaultTenant == null)
        {
            defaultTenant = new Tenant { Name = defaultTenantName, TenantType = TenantType.Standard, IsActive = true };
            db.Tenants.Add(defaultTenant);
            await db.SaveChangesAsync();
        }

        if (bootstrapUser != null && adminRole != null)
        {
            var hasMembership = await db.TenantMemberships.IgnoreQueryFilters()
                .AnyAsync(m => m.UserId == bootstrapUser.Id && m.TenantId == defaultTenant.Id);
            if (!hasMembership)
            {
                db.TenantMemberships.Add(new TenantMembership
                {
                    UserId = bootstrapUser.Id,
                    TenantId = defaultTenant.Id,
                    Status = TenantMembershipStatus.Active
                });
                await db.SaveChangesAsync();
            }

            var hasTenantRole = await db.UserTenantRoles.IgnoreQueryFilters()
                .AnyAsync(r => r.UserId == bootstrapUser.Id && r.TenantId == defaultTenant.Id && r.RoleId == adminRole.Id);
            if (!hasTenantRole)
            {
                db.UserTenantRoles.Add(new UserTenantRole
                {
                    UserId = bootstrapUser.Id,
                    TenantId = defaultTenant.Id,
                    RoleId = adminRole.Id
                });
                await db.SaveChangesAsync();
            }
        }
    }
}

try
{
    app.Run();
}
finally
{
    Log.CloseAndFlush();
}

// Random password for a generated bootstrap admin: 20 chars from a CSPRNG over an
// unambiguous alphabet, plus one of each required class so it always clears the
// default Identity complexity rules. Only used when BootstrapAdminPassword is unset.
static string GenerateBootstrapPassword()
{
    const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
    return System.Security.Cryptography.RandomNumberGenerator.GetString(alphabet, 20) + "Aa1!";
}
