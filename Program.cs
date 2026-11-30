using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Kim;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
// The invitation code is part of the URL before the browser receives its cookie.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var greeting = builder.Configuration.GetSection("Greeting").Get<GreetingSettings>() ?? new();
var dataDirectory = Path.GetFullPath(greeting.DataDirectory, builder.Environment.ContentRootPath);
if (Environment.GetEnvironmentVariable("ASPNETCORE_TEMP") is { Length: > 0 } tempDirectory)
{
    Directory.CreateDirectory(tempDirectory);
}

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = UploadStore.RequestLimit);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = UploadStore.RequestLimit);
builder.Services.AddDataProtection()
    .SetApplicationName("KimGreetings")
    .PersistKeysToFileSystem(Directory.CreateDirectory(Path.Combine(dataDirectory, "keys")));
builder.Services.AddRazorPages();
builder.Services.AddSingleton(greeting);
builder.Services.AddSingleton(new UploadStore(dataDirectory));
builder.Services.AddSingleton(services => new GreetingCopy(
    dataDirectory, greeting.RecipientName, services.GetRequiredService<ILogger<GreetingCopy>>()));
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

if (!string.IsNullOrWhiteSpace(greeting.InviteCode))
{
    const string inviteCookie = "kim-invitation";
    var expectedCode = SHA256.HashData(Encoding.UTF8.GetBytes(greeting.InviteCode));

    app.Use(async (context, next) =>
    {
        context.Response.Headers.CacheControl = "no-store";
        if (context.Request.Path == "/" && HttpMethods.IsGet(context.Request.Method) &&
            context.Request.Query.TryGetValue("invite", out var invitation) &&
            MatchesCode(invitation.ToString()))
        {
            context.Response.Cookies.Append(inviteCookie, greeting.InviteCode, new CookieOptions
            {
                HttpOnly = true,
                Secure = context.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = "/"
            });
            context.Response.Redirect("/");
            return;
        }

        if (MatchesCode(context.Request.Cookies[inviteCookie]))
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
    });

    bool MatchesCode(string? supplied) => supplied is not null &&
        CryptographicOperations.FixedTimeEquals(expectedCode, SHA256.HashData(Encoding.UTF8.GetBytes(supplied)));
}

app.UseRouting();
app.UseRateLimiter();
app.MapRazorPages();
app.Run();
