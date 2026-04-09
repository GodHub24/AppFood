using System.Net;
using System.Net.Security;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ServerFood.Data;
using ServerFood.Helpers;
using ServerFood.Logging;
using ServerFood.Options;
using ServerFood.Services;
using IPNetwork = System.Net.IPNetwork;

AppPaths.EnsureFolders();
SQLitePCL.Batteries_V2.Init();

var builder = WebApplication.CreateBuilder(args);
const long MaxPhotoUploadSizeBytes = 15 * 1024 * 1024;
const int MaxPhotoUploadSizeMb = 15;

builder.WebHost.UseUrls("http://0.0.0.0:5032");
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = MaxPhotoUploadSizeBytes;
});

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = MaxPhotoUploadSizeBytes;
    options.ValueLengthLimit = 8 * 1024;
    options.MultipartHeadersLengthLimit = 16 * 1024;
});

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddProvider(new AppFileLoggerProvider(AppPaths.LogsPath));

string dataProtectionKeysPath = Path.Combine(AppPaths.RootDirectory, "keys");
Directory.CreateDirectory(dataProtectionKeysPath);

IDataProtectionBuilder dataProtectionBuilder = builder.Services.AddDataProtection()
    .SetApplicationName("AppFood.Server")
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));

if (OperatingSystem.IsWindows())
{
    dataProtectionBuilder.ProtectKeysWithDpapi(protectToLocalMachine: true);
}

builder.Services.AddSingleton<ISecretProvider, SecretProvider>();
builder.Services.AddSingleton<IJwtSigningKeyStore, JwtSigningKeyStore>();

bool trustAllForwardedHeaders = builder.Configuration.GetValue<bool>("Security:TrustAllForwardedHeaders");
string[] configuredTrustedProxies = builder.Configuration.GetSection("Security:TrustedReverseProxies").Get<string[]>() ?? Array.Empty<string>();
string[] configuredTrustedNetworks = builder.Configuration.GetSection("Security:TrustedReverseProxyNetworks").Get<string[]>() ?? Array.Empty<string>();
bool hasConfiguredTrustedProxySources = configuredTrustedProxies.Any(value => !string.IsNullOrWhiteSpace(value)) ||
                                        configuredTrustedNetworks.Any(value => !string.IsNullOrWhiteSpace(value));
bool strictProxyValidation = !builder.Environment.IsDevelopment();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.ForwardLimit = 2;
    options.RequireHeaderSymmetry = false;

    if (trustAllForwardedHeaders)
    {
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        return;
    }

    if (!hasConfiguredTrustedProxySources)
    {
        return;
    }

    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();

    foreach (string candidate in configuredTrustedProxies)
    {
        string normalized = candidate.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            continue;
        }

        if (!IPAddress.TryParse(normalized, out IPAddress? parsed))
        {
            if (strictProxyValidation)
            {
                throw new InvalidOperationException($"Invalid Security:TrustedReverseProxies entry '{candidate}'.");
            }

            continue;
        }

        options.KnownProxies.Add(parsed);
    }

    foreach (string candidate in configuredTrustedNetworks)
    {
        string normalized = candidate.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            continue;
        }

        if (!TryParseIpNetwork(normalized, out IPNetwork parsedNetwork))
        {
            if (strictProxyValidation)
            {
                throw new InvalidOperationException($"Invalid Security:TrustedReverseProxyNetworks entry '{candidate}'. Use CIDR format.");
            }

            continue;
        }

        options.KnownIPNetworks.Add(parsedNetwork);
    }

    if ((options.KnownProxies.Count + options.KnownIPNetworks.Count) == 0 && strictProxyValidation)
    {
        throw new InvalidOperationException(
            "No valid reverse proxy addresses configured. " +
            "Set Security:TrustedReverseProxies/Security:TrustedReverseProxyNetworks or Security:TrustAllForwardedHeaders=true in Development only.");
    }
});

builder.Services.AddOptions<GigaChatOptions>()
    .Bind(builder.Configuration.GetSection(GigaChatOptions.SectionName))
    .ValidateDataAnnotations();

builder.Services.AddOptions<AuthOptions>()
    .Bind(builder.Configuration.GetSection(AuthOptions.SectionName))
    .ValidateDataAnnotations();

bool ignoreGigaChatSslErrors = builder.Configuration.GetValue<bool>("GigaChat:IgnoreSslErrors");

builder.Services.AddHttpClient("GigaChat", client =>
    {
        client.Timeout = TimeSpan.FromSeconds(30);
    })
    .ConfigurePrimaryHttpMessageHandler(() =>
    {
        HttpClientHandler handler = new();

        HashSet<string> gigaChatHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            "ngw.devices.sberbank.ru",
            "gigachat.devices.sberbank.ru"
        };
        if (Uri.TryCreate(builder.Configuration["GigaChat:OAuthUrl"], UriKind.Absolute, out Uri? oauthUri))
        {
            gigaChatHosts.Add(oauthUri.Host);
        }

        if (Uri.TryCreate(builder.Configuration["GigaChat:ApiUrl"], UriKind.Absolute, out Uri? apiUri))
        {
            gigaChatHosts.Add(apiUri.Host);
        }

        if (ignoreGigaChatSslErrors)
        {
            handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
            return handler;
        }

        handler.ServerCertificateCustomValidationCallback = (request, certificate, _, sslPolicyErrors) =>
        {
            if (sslPolicyErrors == SslPolicyErrors.None)
            {
                return true;
            }

            if (request?.RequestUri is null || certificate is null)
            {
                return false;
            }

            if (!gigaChatHosts.Contains(request.RequestUri.Host))
            {
                return false;
            }

            // Some Linux trust stores may not include the current root chain for GigaChat yet.
            // Accept only chain errors for known hosts and still require cert validity period.
            if ((sslPolicyErrors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0)
            {
                return false;
            }

            DateTime utcNow = DateTime.UtcNow;
            return certificate.NotBefore.ToUniversalTime() <= utcNow &&
                   certificate.NotAfter.ToUniversalTime() >= utcNow;
        };

        return handler;
    });

string? developmentDbFallbackKey = builder.Environment.IsDevelopment()
    ? "dev-only-sqlcipher-key-change-before-production-0123456789abcdef"
    : null;

builder.Services.AddScoped<IGigaChatRecipeService, GigaChatRecipeService>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IUserSecurityService, UserSecurityService>();
builder.Services.AddSingleton<ISensitiveDataProtector, SensitiveDataProtector>();

builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
{
    ISecretProvider secretProvider = serviceProvider.GetRequiredService<ISecretProvider>();
    SecretValue dbSecret = secretProvider.GetRequiredSecret("APPFOOD_DB_ENCRYPTION_KEY", developmentDbFallbackKey);

    SqliteConnectionStringBuilder connectionBuilder = new()
    {
        DataSource = AppPaths.DatabasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Password = dbSecret.Value,
        Cache = SqliteCacheMode.Shared,
        DefaultTimeout = 30
    };

    options.UseSqlite(connectionBuilder.ToString());
});

string[] configuredCorsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
string[] defaultCorsOrigins =
{
    "http://localhost:5032",
    "http://127.0.0.1:5032",
    "http://10.0.2.2:5032"
};

string[] allowedOrigins = configuredCorsOrigins.Length == 0 ? defaultCorsOrigins : configuredCorsOrigins;

if (!builder.Environment.IsDevelopment())
{
    string allowedHostsSetting = builder.Configuration["AllowedHosts"] ?? string.Empty;
    string[] allowedHosts = allowedHostsSetting
        .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    if (allowedHosts.Length == 0 || allowedHosts.Any(host => host == "*" || host == "*.*"))
    {
        throw new InvalidOperationException("AllowedHosts must be explicitly configured for non-development environments.");
    }

    if (configuredCorsOrigins.Length == 0)
    {
        throw new InvalidOperationException("Cors:AllowedOrigins must be explicitly configured for non-development environments.");
    }

    bool hasInvalidOrigin = allowedOrigins.Any(origin =>
        !Uri.TryCreate(origin, UriKind.Absolute, out Uri? parsedOrigin) ||
        !string.Equals(parsedOrigin.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));

    if (hasInvalidOrigin)
    {
        throw new InvalidOperationException("Cors:AllowedOrigins must contain only absolute HTTPS origins in non-development environments.");
    }
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("AppFoodCors", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<AuthOptions>, IJwtSigningKeyStore, IWebHostEnvironment>((options, authOptionsAccessor, keyStore, environment) =>
    {
        AuthOptions authOptions = authOptionsAccessor.Value;
        options.RequireHttpsMetadata = !environment.IsDevelopment();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = authOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = authOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeyResolver = (_, _, kid, _) => keyStore.GetValidationKeys(kid).ToList(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            RequireSignedTokens = true
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/problem+json";
        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Title = "Too Many Requests",
            Detail = "Request rate limit exceeded. Retry later.",
            Status = StatusCodes.Status429TooManyRequests
        }, token);
    };

    options.AddPolicy("auth", httpContext =>
    {
        string partitionKey = GetRateLimitPartitionKey(httpContext, "auth");
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = 10,
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });

    options.AddPolicy("api", httpContext =>
    {
        string partitionKey = GetRateLimitPartitionKey(httpContext, "api");
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = 120,
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
});

builder.Services.AddProblemDetails();
builder.Services.AddResponseCaching();

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            List<string> errors = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid value." : e.ErrorMessage)
                .Distinct()
                .Take(30)
                .ToList();

            return new BadRequestObjectResult(new
            {
                message = "Validation failed.",
                errors
            });
        };
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.Logger.LogInformation(
    "StartupLimits PhotoUploadMaxSizeMb={PhotoUploadMaxSizeMb}",
    MaxPhotoUploadSizeMb);

using (IServiceScope scope = app.Services.CreateScope())
{
    ISecretProvider secretProvider = scope.ServiceProvider.GetRequiredService<ISecretProvider>();
    IJwtSigningKeyStore jwtSigningKeyStore = scope.ServiceProvider.GetRequiredService<IJwtSigningKeyStore>();
    ILogger<Program> startupLogger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    ValidateProductionSecretPolicy(
        app.Environment,
        app.Configuration,
        secretProvider,
        jwtSigningKeyStore,
        developmentDbFallbackKey,
        startupLogger);

    AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    SecretValue dbCurrentKey = secretProvider.GetRequiredSecret("APPFOOD_DB_ENCRYPTION_KEY", developmentDbFallbackKey);
    SecretValue? dbPreviousKey = secretProvider.GetOptionalSecret("APPFOOD_DB_ENCRYPTION_KEY_PREVIOUS");
    bool allowPlaintextMigration = app.Configuration.GetValue<bool>("Database:AllowPlaintextMigration");

    SqliteEncryptionBootstrapper.EnsureEncryptedDatabase(
        AppPaths.DatabasePath,
        dbCurrentKey.Value,
        dbPreviousKey?.Value,
        allowPlaintextMigration,
        startupLogger);

    db.Database.EnsureCreated();
    DatabaseSchemaBootstrapper.EnsureCompatSchema(db);
    SqliteEncryptionBootstrapper.ApplyRecommendedPragmas(AppPaths.DatabasePath, dbCurrentKey.Value, startupLogger);
}

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        IExceptionHandlerPathFeature? exceptionFeature = context.Features.Get<IExceptionHandlerPathFeature>();
        ILogger<Program> logger = context.RequestServices.GetRequiredService<ILogger<Program>>();

        if (exceptionFeature?.Error is not null)
        {
            logger.LogError(exceptionFeature.Error, "Unhandled server exception.");
        }

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";

        ProblemDetails details = new()
        {
            Title = "Internal Server Error",
            Detail = "Unexpected server error.",
            Status = StatusCodes.Status500InternalServerError,
            Instance = context.Request.Path
        };

        details.Extensions["traceId"] = context.TraceIdentifier;
        await context.Response.WriteAsJsonAsync(details);
    });
});

app.UseForwardedHeaders();

bool requireHttps = builder.Configuration.GetValue<bool?>("Security:RequireHttps") ?? !app.Environment.IsDevelopment();
if (requireHttps)
{
    app.UseHttpsRedirection();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();
app.UseCors("AppFoodCors");
app.UseResponseCaching();

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
    await next();
});

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(AppPaths.ImagesPath),
    RequestPath = "/images"
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", [AllowAnonymous] () => Results.Ok(new
{
    message = "AppFood API is running.",
    timestampUtc = DateTime.UtcNow
}));

app.MapControllers();

app.Run();

static string GetRateLimitPartitionKey(HttpContext context, string policyName)
{
    string ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    return $"{policyName}:{ip}";
}

static void ValidateProductionSecretPolicy(
    IHostEnvironment environment,
    IConfiguration configuration,
    ISecretProvider secretProvider,
    IJwtSigningKeyStore jwtSigningKeyStore,
    string? developmentDbFallbackKey,
    ILogger logger)
{
    JwtSigningKeyMaterial activeJwtKey = jwtSigningKeyStore.GetActiveSigningKey();
    SecretValue dbSecret = secretProvider.GetRequiredSecret("APPFOOD_DB_ENCRYPTION_KEY", developmentDbFallbackKey);
    ValidateReverseProxyHeadersPolicy(environment, configuration);

    bool requireExternalProvider = configuration.GetValue<bool?>("Secrets:RequireExternalProvider")
        ?? !environment.IsDevelopment();

    if (!requireExternalProvider)
    {
        SecretValue? optionalGigaChatSecret = secretProvider.GetOptionalSecret("GIGACHAT_API_KEY");
        if (optionalGigaChatSecret is null)
        {
            logger.LogWarning(
                "SecurityEvent={Event} Detail={Detail}",
                "OptionalSecretMissing",
                "GIGACHAT_API_KEY is not configured. AI recipe generation will be unavailable.");
        }

        return;
    }

    SecretValue gigaChatSecret = secretProvider.GetRequiredSecret("GIGACHAT_API_KEY");

    if (activeJwtKey.Source != SecretSource.File)
    {
        throw new InvalidOperationException(
            "Production requires centralized secret management for JWT key ring. " +
            "Use APPFOOD_JWT_KEYRING_JSON_FILE (or APPFOOD_SECRETS_DIR).");
    }

    if (gigaChatSecret.Source != SecretSource.File)
    {
        throw new InvalidOperationException(
            "Production requires centralized secret management for GIGACHAT_API_KEY. " +
            "Use GIGACHAT_API_KEY_FILE (or APPFOOD_SECRETS_DIR).");
    }

    if (dbSecret.Source != SecretSource.File)
    {
        throw new InvalidOperationException(
            "Production requires centralized secret management for APPFOOD_DB_ENCRYPTION_KEY. " +
            "Use APPFOOD_DB_ENCRYPTION_KEY_FILE (or APPFOOD_SECRETS_DIR).");
    }

    logger.LogInformation(
        "SecurityEvent={Event} JwtSource={JwtSource} GigaChatSource={GigaChatSource} DbSource={DbSource}",
        "ExternalSecretProviderValidated",
        activeJwtKey.Source,
        gigaChatSecret.Source,
        dbSecret.Source);
}

static void ValidateReverseProxyHeadersPolicy(IHostEnvironment environment, IConfiguration configuration)
{
    if (environment.IsDevelopment())
    {
        return;
    }

    bool requireHttps = configuration.GetValue<bool?>("Security:RequireHttps") ?? true;
    if (!requireHttps)
    {
        return;
    }

    bool trustAllForwardedHeaders = configuration.GetValue<bool>("Security:TrustAllForwardedHeaders");
    if (trustAllForwardedHeaders)
    {
        throw new InvalidOperationException(
            "Security:TrustAllForwardedHeaders=true is forbidden in non-development environments.");
    }

    string[] trustedProxies = configuration.GetSection("Security:TrustedReverseProxies").Get<string[]>() ?? Array.Empty<string>();
    string[] trustedNetworks = configuration.GetSection("Security:TrustedReverseProxyNetworks").Get<string[]>() ?? Array.Empty<string>();

    bool hasAnyTrustedSource = trustedProxies.Any(value => !string.IsNullOrWhiteSpace(value)) ||
                               trustedNetworks.Any(value => !string.IsNullOrWhiteSpace(value));

    if (!hasAnyTrustedSource)
    {
        throw new InvalidOperationException(
            "Configure Security:TrustedReverseProxies or Security:TrustedReverseProxyNetworks for HTTPS behind reverse proxy.");
    }
}

static bool TryParseIpNetwork(string rawValue, out IPNetwork network)
{
    if (IPNetwork.TryParse(rawValue, out IPNetwork parsed))
    {
        network = parsed;
        return true;
    }

    network = default;
    return false;
}
