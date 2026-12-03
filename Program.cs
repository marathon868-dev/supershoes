using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SuperShoes.Data;
using SuperShoes.Services;

var builder = WebApplication.CreateBuilder(args);

// Render (и другие PaaS) передают порт через переменную PORT.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

var connectionString = ResolveConnectionString(builder.Configuration, builder.Environment);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(
        connectionString,
        npgsql =>
        {
            npgsql.CommandTimeout(30);
        }));

// Render завершает TLS на своём прокси и передаёт исходную схему в X-Forwarded-Proto.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(4);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Name = ".SuperShoes.Session";
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/account/login";
        options.AccessDeniedPath = "/account/denied";
        options.Cookie.Name = ".SuperShoes.Auth";
        options.Cookie.HttpOnly = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Staff", policy => policy.RequireRole("admin", "manager"));
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("admin"));
});

builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<DataSeeder>();

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseDeveloperExceptionPage();
}

app.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}");

// В контейнере HTTPS терминируется на прокси Render, локальный редирект не нужен.
if (Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") != "true")
{
    app.UseHttpsRedirection();
}

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapGet("/healthz", () => Results.Text("ok", "text/plain"));
app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var seeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
    const int maxAttempts = 12;

    var dbTarget = new NpgsqlConnectionStringBuilder(connectionString);
    logger.LogInformation(
        "PostgreSQL: {Host}:{Port}, база {Database}, пользователь {Username}",
        dbTarget.Host,
        dbTarget.Port,
        dbTarget.Database,
        dbTarget.Username);

    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            await seeder.SeedAsync();
            break;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            logger.LogWarning(
                ex,
                "База данных недоступна (попытка {Attempt}/{MaxAttempts}). Повтор через 5 секунд...",
                attempt,
                maxAttempts);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Не удалось подготовить базу данных после {MaxAttempts} попыток", maxAttempts);
            throw;
        }
    }
}

app.Run();

static string ResolveConnectionString(IConfiguration configuration, IHostEnvironment environment)
{
    var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
    if (!string.IsNullOrWhiteSpace(databaseUrl))
    {
        return NormalizeConnectionString(databaseUrl);
    }

    var configured = Environment.GetEnvironmentVariable("ConnectionStrings__Default");
    if (!string.IsNullOrWhiteSpace(configured))
    {
        return NormalizeConnectionString(configured);
    }

    // В контейнере Render локальная база из appsettings.json недоступна:
    // без переменной окружения приложение молча пыталось бы подключиться к 127.0.0.1.
    if (environment.IsProduction()
        && Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true")
    {
        throw new InvalidOperationException(
            "Не задана строка подключения к PostgreSQL. " +
            "В Render откройте Environment и добавьте ConnectionStrings__Default " +
            "(Internal Database URL) или DATABASE_URL, затем выполните redeploy.");
    }

    var fallback = configuration.GetConnectionString("Default");
    if (!string.IsNullOrWhiteSpace(fallback))
    {
        return NormalizeConnectionString(fallback);
    }

    throw new InvalidOperationException(
        "Не задана строка подключения: укажите ConnectionStrings__Default или DATABASE_URL.");
}

static string NormalizeConnectionString(string value)
{
    // Render отдаёт DATABASE_URL в формате postgres://user:password@host:port/database.
    if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
        && !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        return value;
    }

    var uri = new Uri(value);
    var userInfo = uri.UserInfo;
    var separator = userInfo.IndexOf(':');
    var username = separator >= 0 ? userInfo[..separator] : userInfo;
    var password = separator >= 0 ? userInfo[(separator + 1)..] : string.Empty;

    var builder = new NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.IsDefaultPort ? 5432 : uri.Port,
        Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
        Username = Uri.UnescapeDataString(username),
        Password = Uri.UnescapeDataString(password),
        SslMode = SslMode.Prefer
    };

    return builder.ConnectionString;
}