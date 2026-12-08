using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

var builder = WebApplication.CreateBuilder(args);

// Demo is an isolated deployment and must provide its own database connection.
// Override the normal connection name so the rest of the app uses one setting.
if (builder.Environment.IsEnvironment("Demo"))
{
    var demoConnectionString = builder.Configuration.GetConnectionString("DemoConnection");
    if (string.IsNullOrWhiteSpace(demoConnectionString))
    {
        throw new InvalidOperationException(
            "ConnectionStrings:DemoConnection must be configured in the Demo environment.");
    }

    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:DefaultConnection"] = demoConnectionString
    });
}

// Require sign-in by default, then grant page-specific roles where needed.
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/Account/Login");
    options.Conventions.AllowAnonymousToPage("/Error");
    options.Conventions.AllowAnonymousToPage("/Account/SetupAdmin");
    options.Conventions.AllowAnonymousToPage("/Account/AccessDenied");
    options.Conventions.AllowAnonymousToPage("/Public/Announcements");

    options.Conventions.AuthorizeFolder("/Members", "MembershipAccess");
    options.Conventions.AuthorizeFolder("/MemberTypes", "MembershipAccess");
    options.Conventions.AuthorizeFolder("/Categories", "MembershipAccess");
    options.Conventions.AuthorizeFolder("/Groups", "MembershipAccess");
    options.Conventions.AuthorizePage("/Activities/Index", "ActivityViewAccess");
    options.Conventions.AuthorizePage("/Activities/Events", "AttendanceAccess");
    options.Conventions.AuthorizePage("/Activities/Create", "ActivityManagementAccess");
    options.Conventions.AuthorizePage("/Activities/Edit", "ActivityManagementAccess");
    options.Conventions.AuthorizePage("/Activities/Delete", "ActivityManagementAccess");
    options.Conventions.AuthorizePage("/Activities/Participants", "ActivityManagementAccess");
    options.Conventions.AuthorizeFolder("/ActivityTypes", "ActivityManagementAccess");
    options.Conventions.AuthorizeFolder("/Events", "EventAccess");
    options.Conventions.AuthorizeFolder("/Announcements", "AnnouncementAccess");

    options.Conventions.AuthorizeFolder("/Contributions", "FinanceAccess");
    options.Conventions.AuthorizeFolder("/ContributionTypes", "FinanceAccess");

    options.Conventions.AuthorizePage("/Reports/Index", "ReportsAccess");
    options.Conventions.AuthorizePage("/Reports/Events", "EventReportsAccess");
    options.Conventions.AuthorizePage("/Reports/Attendance", "AttendanceReportsAccess");
    options.Conventions.AuthorizePage("/Reports/Activities", "ActivityReportsAccess");

    options.Conventions.AuthorizeFolder("/Account/Users", "UserAccountManagement");
    options.Conventions.AuthorizeFolder("/Audit", "AdminOnly");
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        // These cookie settings protect the signed-in session in the browser.
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.Cookie.Name = "ChurchOrganization.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;

        // Check the database stamp so role, password, and account changes revoke old cookies.
        options.Events.OnValidatePrincipal = async context =>
        {
            var userIdText = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var cookieStamp = context.Principal?.FindFirstValue("SecurityStamp");
            if (!int.TryParse(userIdText, out var userId) || string.IsNullOrWhiteSpace(cookieStamp))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            var configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(context.HttpContext.RequestAborted);
            const string sql = """
                SELECT security_stamp, is_active
                FROM users
                WHERE user_id = @userId;
                """;
            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@userId", userId);
            await using var reader = await command.ExecuteReaderAsync(context.HttpContext.RequestAborted);

            if (!await reader.ReadAsync(context.HttpContext.RequestAborted)
                || !reader.GetBoolean("is_active")
                || !string.Equals(cookieStamp, reader.GetString("security_stamp"), StringComparison.Ordinal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

// Throttle repeated login submissions per client address; other pages are unaffected.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var isLoginPost = HttpMethods.IsPost(context.Request.Method)
            && string.Equals(context.Request.Path.Value, "/Account/Login", StringComparison.OrdinalIgnoreCase);
        if (!isLoginPost)
            return RateLimitPartition.GetNoLimiter("not-a-login-request");

        var clientAddress = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(clientAddress, _ =>
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin"));
    options.AddPolicy("UserAccountManagement", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Membership Officer"));
    options.AddPolicy("MembershipAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Membership Officer"));
    options.AddPolicy("ActivityViewAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Activity Coordinator", "Attendance Officer"));
    options.AddPolicy("ActivityManagementAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Activity Coordinator"));
    options.AddPolicy("AttendanceAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Activity Coordinator", "Attendance Officer"));
    options.AddPolicy("EventAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Event Coordinator"));
    options.AddPolicy("FinanceAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Finance Officer"));
    options.AddPolicy("ReportsAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole(
            "Admin", "Finance Officer", "Management",
            "Activity Coordinator", "Attendance Officer", "Event Coordinator",
            "Membership Officer"));
    options.AddPolicy("AttendanceReportsAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Activity Coordinator", "Attendance Officer", "Management"));
    options.AddPolicy("ActivityReportsAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Activity Coordinator", "Management"));
    options.AddPolicy("EventReportsAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Event Coordinator", "Management"));
    options.AddPolicy("AnnouncementAccess", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin", "Management"));
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuditService>();

var app = builder.Build();

// Show friendly errors and add HSTS outside local development.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Record authenticated form submissions that did not write a detailed audit entry.
app.Use(async (context, next) =>
{
    await next();

    if (HttpMethods.IsPost(context.Request.Method)
        && context.User.Identity?.IsAuthenticated == true
        && context.Response.StatusCode < 400
        && !context.Items.ContainsKey(AuditService.AuditWrittenItemKey))
    {
        try
        {
            var audit = context.RequestServices.GetRequiredService<AuditService>();
            await audit.WriteAsync(
                "Page Action",
                "POST",
                $"{context.Request.Path} completed with status {context.Response.StatusCode}.",
                context.Request.RouteValues.TryGetValue("id", out var routeId)
                    ? Convert.ToString(routeId) : null);
        }
        catch (Exception ex)
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("AuditTrail");
            logger.LogError(ex, "Unable to write an audit record.");
        }
    }
});

app.MapRazorPages();
app.Run();
