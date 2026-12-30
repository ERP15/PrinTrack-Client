using System.Threading.RateLimiting;
using System.Diagnostics;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using Rotativa.AspNetCore;
using PrintTrack.Services;

var builder = WebApplication.CreateBuilder(args);

//Services
builder.Services.AddControllersWithViews();

// HSTS (configured for production)
builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(365);
});

// Rate limiting (global and per-IP)
builder.Services.AddRateLimiter(options =>
{
    // Per-IP fixed window limiter (auth endpoints will be throttled via same global limiter)
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "anon",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,                 
                Window = TimeSpan.FromMinutes(1), 
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    options.OnRejected = (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return new ValueTask();
    };
});

// Database
builder.Services.AddDbContext<ApplicationDBContext>(options =>
    options.UseMySql(builder.Configuration.GetConnectionString("DefaultConnection"),
        new MySqlServerVersion(new Version(8, 0, 21))));

// DI
builder.Services.AddScoped<IEmailServices, EmailServices>();
builder.Services.AddScoped<IMFAService, MFAServices>();
builder.Services.AddScoped<IDatabaseBackupService, DatabaseBackupService>();
builder.Services.AddHttpClient<AzureBlobBackupClient>();
builder.Services.AddHostedService<ScheduledBackupService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<SessionActivityService>();
builder.Services.AddHttpClient<IPythonApiClient, PythonApiClient>(c => c.Timeout = TimeSpan.FromMinutes(5));

// Authentication (cookie)
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Login/Login";
        options.AccessDeniedPath = "/Login/Login";
        options.Cookie.Name = "PrintTrack.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict; // stricter
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromSeconds(SessionActivityService.TimeoutSeconds);
    });

builder.Services.AddAuthorization();

// HTTP client registration (limit timeout kept)
builder.Services.AddHttpClient("ForecastAPI", c =>
{
    var baseUrl = builder.Configuration["ForecastApi:BaseUrl"] ?? "http://localhost:5000/";
    c.BaseAddress = new Uri(baseUrl);
    c.Timeout = TimeSpan.FromSeconds(30);
});

// Antiforgery is used via [ValidateAntiForgeryToken] on POSTs — keep using it.
// Optionally register a global antiforgery policy here.

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();
    await dbContext.Database.MigrateAsync();

    // Ensure Wholesale ServicePrices include Bond Paper (1x) and upgraded Carbonless (2x) defaults
    var existingWholesalePrices = await dbContext.ServicePrices
        .Where(sp => sp.ServiceType == "Wholesale Printing Service")
        .ToListAsync();

    var wholesalePricesChanged = false;
    foreach (var kvp in PaperVariantCatalog.DefaultWholesaleServicePrices)
    {
        var existing = existingWholesalePrices.FirstOrDefault(e =>
            string.Equals(e.OptionKey, kvp.Key, StringComparison.Ordinal));
        if (existing == null)
        {
            dbContext.ServicePrices.Add(new PrintTrack.Models.ServicePrice
            {
                ServiceType = "Wholesale Printing Service",
                OptionKey = kvp.Key,
                UnitPrice = kvp.Value,
                IsActive = true
            });
            wholesalePricesChanged = true;
        }
        else if (kvp.Key.StartsWith("Carbonless ", StringComparison.Ordinal))
        {
            // Upgrade legacy 1x Carbonless prices (which were actually Bond Paper prices) to 2x
            var bondKey = "Bond Paper " + kvp.Key.Substring("Carbonless ".Length);
            if (PaperVariantCatalog.DefaultWholesaleServicePrices.TryGetValue(bondKey, out var legacyBondPrice) &&
                existing.UnitPrice == legacyBondPrice)
            {
                existing.UnitPrice = kvp.Value;
                wholesalePricesChanged = true;
            }
        }
    }

    if (wholesalePricesChanged)
    {
        await dbContext.SaveChangesAsync();
    }
}

var pythonApiDir = Path.Combine(app.Environment.ContentRootPath, "PythonAPI");
if (!Directory.Exists(pythonApiDir))
{
    pythonApiDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "PythonAPI"));
}

var pythonExcutable = GetPythonExecutable(pythonApiDir);

var pythonAPIPath = Path.Combine(pythonApiDir, "app.py");

var pythonProcess = new Process
{
    StartInfo = new ProcessStartInfo
    {
        FileName = pythonExcutable,
        Arguments = $"\"{pythonAPIPath}\"",
        WorkingDirectory = Path.GetDirectoryName(pythonAPIPath),
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    }

};

try
{
    if (File.Exists(pythonAPIPath))
    { 
        pythonProcess.OutputDataReceived += (sender, args) =>
        { 
            if (!string.IsNullOrEmpty(args.Data))
            {
                Console.WriteLine($"[PythonAPI] {args.Data}");
            }
        
        };
    
        pythonProcess.ErrorDataReceived += (sender, args) =>
        {
            if (!string.IsNullOrEmpty(args.Data))
            {
                Console.WriteLine($"[PythonAPI][Error] {args.Data}");
            }
        };

        pythonProcess.Start();
        pythonProcess.BeginOutputReadLine();
        pythonProcess.BeginErrorReadLine();
        Console.WriteLine("ForecastAPI started successfully.");

        var appLifeTime = app.Services.GetRequiredService<IHostApplicationLifetime>();
        appLifeTime.ApplicationStopping.Register(() =>
        {
            try
            {
                if (!pythonProcess.HasExited)
                {
                    pythonProcess.Kill(entireProcessTree: true);
                    pythonProcess.WaitForExit(5000);
                    Console.WriteLine("PythonAPI process terminated.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error terminating PythonAPI process: {ex.Message}");
            }
            finally
            {
                pythonProcess.Dispose();
            }

        });


    }
    else
    {
        Console.WriteLine($"PythonAPI script not found at {pythonAPIPath}. Please ensure the path is correct.");
    }
}

catch (Exception ex)
{  
    Console.WriteLine($"Failed to start PythonAPI: {ex.Message}");
}


// ---------- Middleware pipeline ----------

// Forwarded headers if behind a proxy/load balancer
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

// Production-only hardening
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(exceptionHandlerApp =>
    {
        exceptionHandlerApp.Run(async context =>
        {
            context.Response.ContentType = "text/html";
            var exceptionHandlerPathFeature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
            var statusCode = context.Response.StatusCode;

            // Redirect to error page with status code
            context.Response.Redirect($"/Home/Error?statusCode={statusCode}");
            await Task.CompletedTask;
        });
    });

    app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
    // HSTS header: tells browsers to use HTTPS for 365 days (production only)
    app.UseHsts();
}

// HTTPS redirection: applied in all environments so the Secure cookie flag works
// correctly. In development, use the "https" launch profile (https://localhost:7248)
// so the redirect target is reachable and SecurePolicy.Always cookies are sent.
app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Apply rate limiting early
app.UseRateLimiter();

// Security headers middleware (CSP example, tune for your app)
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "geolocation=(), microphone=()";
    // HSTS is applied via UseHsts in production above
    await next();
});

app.UseAuthentication();

app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        var sessionActivity = context.RequestServices.GetRequiredService<SessionActivityService>();
        var sessionId = context.User.FindFirst("SessionId")?.Value;

        if (!sessionActivity.IsActive(sessionId))
        {
            sessionActivity.Remove(sessionId);
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            var acceptHeader = context.Request.Headers["Accept"].FirstOrDefault();
            if (context.Request.Path.StartsWithSegments("/Login/Activity") ||
                (acceptHeader?.Contains("application/json", StringComparison.OrdinalIgnoreCase) ?? false))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            context.Response.Redirect("/Login/Login?expired=true");
            return;
        }

        // Check that the account is still active in the database.
        // This terminates the session of a user who was deactivated after they logged in.
        if (int.TryParse(context.User.FindFirst("UserId")?.Value, out var currentUserId))
        {
            var dbContext = context.RequestServices.GetRequiredService<PrintTrack.Data.ApplicationDBContext>();
            var isActiveInDb = await dbContext.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == currentUserId && u.IsActive && !u.IsDeleted);

            if (!isActiveInDb)
            {
                sessionActivity.Remove(sessionId);
                await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

                var acceptHeader = context.Request.Headers["Accept"].FirstOrDefault();
                if (acceptHeader?.Contains("application/json", StringComparison.OrdinalIgnoreCase) ?? false)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }

                context.Response.Redirect("/Login/Login");
                return;
            }
        }

        sessionActivity.Touch(sessionId!);
        context.Response.Headers["Cache-Control"] = "no-store, no-cache";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Expires"] = "0";
    }

    var mustChangePassword = context.User.FindFirst("MustChangePassword")?.Value;
    var path = context.Request.Path;
    var isPasswordChangeRequest = path.StartsWithSegments("/Login/ChangePassword") ||
                                  path.StartsWithSegments("/Login/Logout");

    if (context.User.Identity?.IsAuthenticated == true &&
        bool.TryParse(mustChangePassword, out var mustChange) &&
        mustChange &&
        !isPasswordChangeRequest)
    {
        context.Response.Redirect("/Login/ChangePassword");
        return;
    }

    await next();
});

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Login}/{action=Login}/{id?}");

RotativaConfiguration.Setup(app.Environment.WebRootPath, "Rotativa");

try
{
    app.Run();
}
finally
{
    try { 
        if (!pythonProcess.HasExited)
        {
            pythonProcess.Kill(entireProcessTree: true);
            pythonProcess.WaitForExit();
            Console.WriteLine("PythonAPI process terminated.");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error terminating PythonAPI process: {ex.Message}");
    }

    pythonProcess.Dispose();

}

static string GetPythonExecutable(string scriptDir)
{
    // Try environment variable first
    var pythonPath = Environment.GetEnvironmentVariable("PYTHON_PATH");
    if (!string.IsNullOrEmpty(pythonPath) && File.Exists(pythonPath))
    {
        return pythonPath;
    }

    // Prefer the venv Python bundled with the PythonAPI — it has all required packages installed
    string[] venvCandidates = new[]
    {
        Path.GetFullPath(Path.Combine(scriptDir, "venv", "Scripts", "python.exe")),  // Windows venv
        Path.GetFullPath(Path.Combine(scriptDir, "venv", "bin", "python")),          // Linux/macOS venv
        Path.GetFullPath(Path.Combine(scriptDir, "venv", "bin", "python3")),
    };

    foreach (var venvPath in venvCandidates)
    {
        if (File.Exists(venvPath))
        {
            Console.WriteLine($"Using venv Python: {venvPath}");
            return venvPath;
        }
    }

    // Fallback: try common system installation paths
    string[] commonPaths = new[]
    {
        Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\Python\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\Python\Python313\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Python313\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%APPDATA%\Python\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%APPDATA%\Python\Python313\python.exe"),
        "python",
        "python3",
    };

    foreach (var path in commonPaths)
    {
        try
        {
            if (File.Exists(path))
            {
                Console.WriteLine($"Found Python at: {path}");
                return path;
            }
        }
        catch
        {
            // Continue to next path
        }
    }

    Console.WriteLine("Python not found in common locations, using 'python' from PATH");
    return "python";
}