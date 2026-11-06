using ContactCenter.Data;
using ContactCenter.Configuration;
using ContactCenter.Models;
using ContactCenter.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<PbxOptions>(
    builder.Configuration.GetSection("Pbx")
);
builder.Services.Configure<YeastarOptions>(
    builder.Configuration.GetSection(YeastarOptions.SectionName)
);
builder.Services
    .AddOptions<TranscriptionOptions>()
    .Bind(builder.Configuration.GetSection(TranscriptionOptions.SectionName))
    .Validate(
        options => options.PollIntervalSeconds > 0,
        "Transcription:PollIntervalSeconds must be greater than zero.")
    .Validate(
        options => options.TimeoutMinutes > 0,
        "Transcription:TimeoutMinutes must be greater than zero.")
    .Validate(
        options => !options.Enabled ||
            (!string.IsNullOrWhiteSpace(options.PythonPath) &&
             !string.IsNullOrWhiteSpace(options.ScriptPath) &&
             !string.IsNullOrWhiteSpace(options.RecordingDirectory)),
        "Enabled transcription requires PythonPath, ScriptPath, and RecordingDirectory.")
    .ValidateOnStart();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services
    .AddIdentityCore<User>(options =>
    {
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 8;

        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddMemoryCache();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IContactCenterSettingsService, ContactCenterSettingsService>();
builder.Services.AddScoped<IAsteriskAmiService, AsteriskAmiService>();
builder.Services.AddScoped<AsteriskCallCorrelationService>();
builder.Services.AddSingleton<ICallRecordingFileService, CallRecordingFileService>();
builder.Services.AddSingleton<IParakeetTranscriptionService, ParakeetTranscriptionService>();
builder.Services.AddHostedService<AsteriskAmiEventListenerService>();
builder.Services.AddHostedService<CallTranscriptionWorker>();
builder.Services.AddSingleton<YeastarSmsListenerService>();
builder.Services.AddSingleton<IYeastarSmsCommandSender>(serviceProvider =>
    serviceProvider.GetRequiredService<YeastarSmsListenerService>());
builder.Services.AddHostedService(serviceProvider =>
    serviceProvider.GetRequiredService<YeastarSmsListenerService>());
builder.Services.AddHostedService<SmsSendQueueWorker>();
builder.Services
    .AddHttpClient<IYeastarSmsService, YeastarSmsService>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(10);
    });

builder.Logging.AddFilter(
    "System.Net.Http.HttpClient",
    LogLevel.Warning
);


builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
                         ?? throw new InvalidOperationException("Jwt configuration is missing.");

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ClockSkew = TimeSpan.Zero
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<User>>();
                var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

                if (string.IsNullOrWhiteSpace(userId))
                {
                    context.Fail("Missing user identifier.");
                    return;
                }

                var user = await userManager.FindByIdAsync(userId);

                if (user is null || !user.IsActive)
                {
                    context.Fail("User is inactive.");
                    return;
                }

                var tokenHasAdminRole = context.Principal?.IsInRole("Admin") ?? false;
                var userIsAdmin = await userManager.IsInRoleAsync(user, "Admin");

                if (tokenHasAdminRole && !userIsAdmin)
                {
                    context.Fail("User role has changed.");
                }
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddControllers();
builder.Services.AddProblemDetails();

builder.Services.AddCors(options =>
{
    options.AddPolicy("ReactApp", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://localhost:5174", "http://localhost:5175")
            .AllowCredentials()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("ReactApp");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

await SeedIdentityAsync(app);
await SeedContactCenterSettingsAsync(app);

app.Run();

static async Task SeedContactCenterSettingsAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var transcriptionOptions = scope.ServiceProvider
        .GetRequiredService<IOptions<TranscriptionOptions>>()
        .Value;

    if (await dbContext.ContactCenterSettings.AnyAsync())
    {
        return;
    }

    dbContext.ContactCenterSettings.Add(
        ContactCenterSettingsService.CreateDefaults(transcriptionOptions.Enabled));
    await dbContext.SaveChangesAsync();
}

static async Task SeedIdentityAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
    var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

    string[] roles = ["Admin"];

    foreach (var role in roles)
    {
        if (!await roleManager.RoleExistsAsync(role))
        {
            await roleManager.CreateAsync(new IdentityRole<Guid>(role));
        }
    }

    var adminEmail = config["SeedAdmin:Email"] ?? throw new InvalidOperationException("SeedAdmin:Email is missing.");
    var adminPassword = config["SeedAdmin:Password"] ?? throw new InvalidOperationException("SeedAdmin:Password is missing.");

    var existingAdmin = await userManager.FindByEmailAsync(adminEmail);

    if (existingAdmin is null)
    {
        existingAdmin = new User
        {
            UserName = adminEmail,
            Email = adminEmail,
            EmailConfirmed = true,
            FirstName = config["SeedAdmin:FirstName"] ?? "Admin",
            LastName = config["SeedAdmin:LastName"] ?? "User",
            IsActive = true
        };

        var result = await userManager.CreateAsync(existingAdmin, adminPassword);

        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(x => x.Description));
            throw new Exception($"Failed to create admin user: {errors}");
        }
    }

    if (!await userManager.IsInRoleAsync(existingAdmin, "Admin"))
    {
        var addRoleResult = await userManager.AddToRoleAsync(existingAdmin, "Admin");

        if (!addRoleResult.Succeeded)
        {
            var errors = string.Join(", ", addRoleResult.Errors.Select(x => x.Description));
            throw new Exception($"Failed to assign Admin role: {errors}");
        }
    }
}
