using System.Globalization;
using Aqua.Data;
using Aqua.Filters;
using Aqua.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

// Lets PostgreSQL store normal DateTime values (keeps date handling simple)
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// ---------- 1. MVC (+ the account gate on every action) ----------
builder.Services.AddControllersWithViews(options =>
{
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    options.Filters.Add<AccountGateFilter>();
});

// ---------- 2. PostgreSQL (Npgsql + Entity Framework Core) ----------
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// ---------- 3. Sign in with cookies ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();

// ---------- 4. Our services ----------
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<IEmailSender, EmailSender>();
builder.Services.AddScoped<ActivityLogger>();
builder.Services.AddScoped<AccountGateFilter>();
builder.Services.AddSingleton<FileStorage>();

// Allow 60 MB uploads (ZIP package)
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = 60 * 1024 * 1024);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 60 * 1024 * 1024);

var app = builder.Build();

// ---------- 5. Create tables + demo data (Data/DbInitializer.cs) ----------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        DbInitializer.Initialize(db, app.Environment.IsDevelopment(), logger);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Could not prepare the PostgreSQL database. Check that PostgreSQL is running and the connection string in appsettings.json is correct.");
        throw;
    }
}

// "." as decimal separator for everyone
var culture = new CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = new[] { culture },
    SupportedUICultures = new[] { culture }
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/Home/StatusCodePage", "?code={0}");

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
