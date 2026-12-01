using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Kim;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
// The invitation code is part of the URL before the browser receives its cookie.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var greeting = builder.Configuration.GetSection("Greeting").Get<GreetingSettings>() ?? new();
if (greeting.MaxUploadMb <= 0)
{
    throw new InvalidOperationException("Greeting:MaxUploadMb (MAX_UPLOAD_MB in Compose) must be a positive whole number.");
}

// Leave room for the multipart form fields and headers in addition to the file.
var requestLimit = greeting.MaxUploadBytes + 6 * 1024L * 1024;
var adminCredentials = new AdminCredentials(greeting.AdminPassword);
var dataDirectory = Path.GetFullPath(greeting.DataDirectory, builder.Environment.ContentRootPath);
if (Environment.GetEnvironmentVariable("ASPNETCORE_TEMP") is { Length: > 0 } tempDirectory)
{
    Directory.CreateDirectory(tempDirectory);
}

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = requestLimit);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = requestLimit);
builder.Services.AddDataProtection()
    .SetApplicationName("KimGreetings")
    .PersistKeysToFileSystem(Directory.CreateDirectory(Path.Combine(dataDirectory, "keys")));
builder.Services.AddRazorPages();
builder.Services.AddSingleton(greeting);
builder.Services.AddSingleton(adminCredentials);
builder.Services.AddSingleton(services => new UploadStore(
    dataDirectory, services.GetRequiredService<ILogger<UploadStore>>()));
builder.Services.AddSingleton(services => new GreetingCopy(
    dataDirectory, greeting.RecipientName, services.GetRequiredService<ILogger<GreetingCopy>>()));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/admin/sign-in";
        options.Cookie.Name = "kim-admin";
        options.Cookie.Path = "/admin";
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.Redirect("/admin/sign-in");
            return Task.CompletedTask;
        };
        options.Events.OnValidatePrincipal = async context =>
        {
            if (!adminCredentials.IsCurrent(context.Principal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync();
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        HttpMethods.IsPost(context.Request.Method)
            ? RateLimitPartition.GetConcurrencyLimiter("uploads", _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = 4,
                QueueLimit = 0
            })
            : RateLimitPartition.GetNoLimiter("read"));
    options.AddPolicy("admin-sign-in", context =>
        HttpMethods.IsPost(context.Request.Method)
            ? RateLimitPartition.GetFixedWindowLimiter("admin-sign-in", _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 8,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            })
            : RateLimitPartition.GetNoLimiter("sign-in-page"));
});

var app = builder.Build();
await app.Services.GetRequiredService<UploadStore>().InitializeAsync();
app.Services.GetRequiredService<GreetingCopy>().CreateMissingFiles();

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
    await next(context);
});
app.UseStaticFiles();

const string inviteCookie = "kim-invitation";
var expectedCode = string.IsNullOrWhiteSpace(greeting.InviteCode)
    ? null
    : SHA256.HashData(Encoding.UTF8.GetBytes(greeting.InviteCode));
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/admin"))
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!adminCredentials.IsConfigured)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context);
        return;
    }

    if (expectedCode is null)
    {
        await next(context);
        return;
    }

    context.Response.Headers.CacheControl = "no-store";
    if (context.Request.Path == "/" && HttpMethods.IsGet(context.Request.Method) &&
        context.Request.Query.TryGetValue("invite", out var invitation) &&
        MatchesInvite(invitation.ToString()))
    {
        context.Response.Cookies.Append(inviteCookie, greeting.InviteCode!, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
        context.Response.Redirect("/");
        return;
    }

    if (MatchesInvite(context.Request.Cookies[inviteCookie]))
    {
        await next(context);
        return;
    }

    context.Response.StatusCode = StatusCodes.Status404NotFound;
    if (!HttpMethods.IsHead(context.Request.Method))
    {
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Open the full invitation link to send a video.");
    }

    bool MatchesInvite(string? supplied) => supplied is not null &&
        CryptographicOperations.FixedTimeEquals(expectedCode, SHA256.HashData(Encoding.UTF8.GetBytes(supplied)));
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.Run();
