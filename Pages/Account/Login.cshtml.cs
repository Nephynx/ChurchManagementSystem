using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Account;

public class LoginModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;
    private readonly IWebHostEnvironment _environment;

    public LoginModel(
        IConfiguration configuration,
        AuditService audit,
        IWebHostEnvironment environment)
    {
        _configuration = configuration;
        _audit = audit;
        _environment = environment;
    }

    [BindProperty] public string Username { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public bool RememberMe { get; set; }
    public string? ErrorMessage { get; set; }
    public List<DemoAccountInfo> DemoAccounts { get; set; } = [];
    public List<LoginAccountInfo> LoginAccounts { get; set; } = [];

    public class DemoAccountInfo
    {
        public string Username { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Role { get; set; } = "";
    }

    public class LoginAccountInfo
    {
        public string Username { get; set; } = "";
        public string Role { get; set; } = "";
    }

    private static readonly DemoAccountInfo[] BuiltInDemoAccounts =
    [
        new() { Username = "demo.admin", FullName = "Demo Administrator", Role = "Admin" },
        new() { Username = "demo.membership", FullName = "Demo Membership Officer", Role = "Membership Officer" },
        new() { Username = "demo.activity", FullName = "Demo Activity Coordinator", Role = "Activity Coordinator" },
        new() { Username = "demo.attendance", FullName = "Demo Attendance Officer", Role = "Attendance Officer" },
        new() { Username = "demo.finance", FullName = "Demo Finance Officer", Role = "Finance Officer" },
        new() { Username = "demo.event", FullName = "Demo Event Coordinator", Role = "Event Coordinator" },
        new() { Username = "demo.management", FullName = "Demo Management", Role = "Management" }
    ];

    public static bool IsBuiltInDemoAccount(string username) =>
        BuiltInDemoAccounts.Any(account =>
            string.Equals(account.Username, username, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<DemoAccountInfo> GetBuiltInDemoAccounts() => BuiltInDemoAccounts;

    public async Task<IActionResult> OnGetAsync()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Index");
        }
        if (!HasConnectionString)
        {
            ErrorMessage = "Sign-in is temporarily unavailable. Please try again later.";
            return Page();
        }
        if (await UserCountAsync() == 0 && !DemoAccountsEnabled)
            return RedirectToPage("/Account/SetupAdmin");

        await LoadDemoAccountsAsync();
        await LoadActiveLoginAccountsAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostUseDemoAsync()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Index");
        if (!HasConnectionString)
        {
            ErrorMessage = "Sign-in is temporarily unavailable. Please try again later.";
            return Page();
        }
        if (!IsDemoAccessEnabled)
            return Forbid();

        await LoadDemoAccountsAsync();
        var adminAccount = DemoAccounts.FirstOrDefault(account => account.Role == "Admin");
        if (adminAccount is null || !await SignInDemoAccountAsync(adminAccount, "Demo Login"))
        {
            ErrorMessage = "Demo access is not currently available.";
            await LoadActiveLoginAccountsAsync();
            return Page();
        }

        return RedirectToPage("/Index");
    }

    public async Task<IActionResult> OnPostSwitchDemoRoleAsync(string role)
    {
        if (!IsDemoAccessEnabled || User.FindFirst("DemoAccount")?.Value != "true")
            return Forbid();

        var account = BuiltInDemoAccounts.FirstOrDefault(
            candidate => string.Equals(candidate.Role, role, StringComparison.Ordinal));
        if (account is null)
            return BadRequest("Invalid demo role.");

        if (!await SignInDemoAccountAsync(account, "Demo Role Switch"))
            TempData["Message"] = "That demo role is not currently available.";

        return RedirectToPage("/Index");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!HasConnectionString)
        {
            ErrorMessage = "Sign-in is temporarily unavailable. Please try again later.";
            return Page();
        }

        await LoadDemoAccountsAsync();
        await LoadActiveLoginAccountsAsync();
        Username = Username.Trim();
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Enter both username and password.";
            return Page();
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = """
            SELECT user_id, username, full_name, password_hash, role, security_stamp, is_active
            FROM users WHERE username = @username LIMIT 1;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@username", Username);
        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync() || !reader.GetBoolean("is_active"))
        {
            ErrorMessage = "Invalid username or password.";
            return Page();
        }

        var userId = reader.GetInt32("user_id");
        var username = reader.GetString("username");
        var fullName = reader.IsDBNull(reader.GetOrdinal("full_name"))
            ? username : reader.GetString("full_name");
        var hash = reader.GetString("password_hash");
        var role = reader.GetString("role");
        var securityStamp = reader.GetString("security_stamp");
        await reader.DisposeAsync();

        var hasher = new PasswordHasher<LoginModel>();
        var verification = hasher.VerifyHashedPassword(this, hash, Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            ErrorMessage = "Invalid username or password.";
            return Page();
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, username),
            new("FullName", fullName),
            new(ClaimTypes.Role, role),
            new("SecurityStamp", securityStamp)
        };
        if (IsDemoAccessEnabled && IsBuiltInDemoAccount(username))
            claims.Add(new Claim("DemoAccount", "true"));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var authProperties = new AuthenticationProperties
        {
            IsPersistent = RememberMe,
            AllowRefresh = true
        };

        if (RememberMe)
        {
            authProperties.ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14);
        }

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            authProperties);

        await _audit.WriteAsync("Account", "Login", $"User '{username}' logged in.");
        return RedirectToPage("/Index");
    }

    private async Task<bool> SignInDemoAccountAsync(DemoAccountInfo account, string auditAction)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = """
            SELECT user_id, username, full_name, role, security_stamp
            FROM users
            WHERE username = @username AND is_active = 1
            LIMIT 1;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@username", account.Username);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()
            || !string.Equals(reader.GetString("role"), account.Role, StringComparison.Ordinal))
        {
            return false;
        }

        var userId = reader.GetInt32("user_id");
        var username = reader.GetString("username");
        var fullName = reader.IsDBNull(reader.GetOrdinal("full_name"))
            ? username
            : reader.GetString("full_name");
        var securityStamp = reader.GetString("security_stamp");
        await reader.DisposeAsync();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, username),
            new("FullName", fullName),
            new(ClaimTypes.Role, account.Role),
            new("SecurityStamp", securityStamp),
            new("DemoAccount", "true")
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { AllowRefresh = true });

        await _audit.WriteAsync("Account", auditAction, $"Demo role '{account.Role}' started.");
        return true;
    }

    private async Task LoadDemoAccountsAsync()
    {
        var isDevelopment = _environment.IsDevelopment();
        var demoAccountsEnabled = isDevelopment || DemoAccountsEnabled;

        if (!demoAccountsEnabled || (isDevelopment && await UserCountAsync() == 0))
            return;

        var configuredDemoPassword = _configuration["DemoAccounts:Password"];
        if (isDevelopment && string.IsNullOrWhiteSpace(configuredDemoPassword))
        {
            return;
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        const string sql = """
            INSERT IGNORE INTO users
                (username, full_name, password_hash, role, is_active, created_at)
            VALUES
                (@username, @fullName, @passwordHash, @role, 1, CURRENT_TIMESTAMP);
            """;

        var hasher = new PasswordHasher<LoginModel>();
        foreach (var account in BuiltInDemoAccounts)
        {
            var demoPassword = isDevelopment
                ? configuredDemoPassword!
                : RoleDemoPassword(account.Role);
            var passwordHash = hasher.HashPassword(this, demoPassword);
            await using var command = new MySqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("@username", account.Username);
            command.Parameters.AddWithValue("@fullName", account.FullName);
            command.Parameters.AddWithValue("@passwordHash", passwordHash);
            command.Parameters.AddWithValue("@role", account.Role);
            await command.ExecuteNonQueryAsync();

            if (!isDevelopment)
            {
                await using var lookup = new MySqlCommand(
                    "SELECT password_hash FROM users WHERE username = @username LIMIT 1;",
                    connection,
                    transaction);
                lookup.Parameters.AddWithValue("@username", account.Username);
                var existingHash = (string?)await lookup.ExecuteScalarAsync();
                if (existingHash is not null
                    && hasher.VerifyHashedPassword(this, existingHash, demoPassword)
                        == PasswordVerificationResult.Failed)
                {
                    await using var update = new MySqlCommand(
                        "UPDATE users SET password_hash = @passwordHash, security_stamp = @securityStamp WHERE username = @username;",
                        connection,
                        transaction);
                    update.Parameters.AddWithValue("@passwordHash", passwordHash);
                    update.Parameters.AddWithValue("@securityStamp", Guid.NewGuid().ToString("N"));
                    update.Parameters.AddWithValue("@username", account.Username);
                    await update.ExecuteNonQueryAsync();
                }
            }
        }

        await transaction.CommitAsync();
        DemoAccounts = BuiltInDemoAccounts.ToList();
    }

    private async Task LoadActiveLoginAccountsAsync()
    {
        LoginAccounts.Clear();

        // Only show account shortcuts on a developer machine or isolated demo.
        // Production usernames should not be enumerable from the public login page.
        if (!_environment.IsDevelopment()
            && (!_environment.IsEnvironment("Demo") || !DemoAccountsEnabled))
            return;

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = """
            SELECT username, role
            FROM users
            WHERE is_active = 1
            ORDER BY username;
            """;
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var username = reader.GetString("username");
            if (IsBuiltInDemoAccount(username))
                continue;

            LoginAccounts.Add(new LoginAccountInfo
            {
                Username = username,
                Role = reader.GetString("role")
            });
        }
    }

    private static string RoleDemoPassword(string role)
    {
        var roleName = new string(role.Where(char.IsLetterOrDigit).ToArray());
        return $"DemoPassword@{roleName}1";
    }

    private bool DemoAccountsEnabled =>
        _configuration.GetValue<bool>("DemoAccounts:Enabled");

    private bool IsDemoAccessEnabled => _environment.IsDevelopment() || DemoAccountsEnabled;

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    private bool HasConnectionString =>
        !string.IsNullOrWhiteSpace(_configuration.GetConnectionString("DefaultConnection"));

    private async Task<int> UserCountAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand("SELECT COUNT(*) FROM users;", connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }
}
