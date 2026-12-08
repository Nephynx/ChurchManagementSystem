using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Hosting;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Account;

public class SetupAdminModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;
    private readonly IWebHostEnvironment _environment;
    public SetupAdminModel(
        IConfiguration configuration,
        AuditService audit,
        IWebHostEnvironment environment)
    {
        _configuration = configuration;
        _audit = audit;
        _environment = environment;
    }

    [BindProperty] public string FullName { get; set; } = "";
    [BindProperty] public string Username { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string ConfirmPassword { get; set; } = "";
    public bool SetupAvailable { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (IsDemoDeployment) return RedirectToPage("Login");

        SetupAvailable = await UserCountAsync() == 0;
        if (!SetupAvailable) return RedirectToPage("Login");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (IsDemoDeployment) return RedirectToPage("Login");

        SetupAvailable = await UserCountAsync() == 0;
        if (!SetupAvailable) return RedirectToPage("Login");

        FullName = FullName.Trim();
        Username = Username.Trim();
        if (FullName.Length is < 2 or > 150)
            ModelState.AddModelError(nameof(FullName), "Enter a valid full name.");
        if (Username.Length is < 4 or > 50 || Username.Any(char.IsWhiteSpace))
            ModelState.AddModelError(nameof(Username), "Username must be 4–50 characters without spaces.");
        if (Password.Length < 10)
            ModelState.AddModelError(nameof(Password), "The administrator password must be at least 10 characters.");
        if (Password != ConfirmPassword)
            ModelState.AddModelError(nameof(ConfirmPassword), "Passwords do not match.");
        if (!ModelState.IsValid) return Page();

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using var count = new MySqlCommand("SELECT COUNT(*) FROM users;", connection, transaction);
        if (Convert.ToInt32(await count.ExecuteScalarAsync()) != 0)
        {
            await transaction.RollbackAsync();
            return RedirectToPage("Login");
        }

        var hash = new PasswordHasher<SetupAdminModel>().HashPassword(this, Password);
        const string sql = """
            INSERT INTO users (username, full_name, password_hash, role, is_active, created_at)
            VALUES (@username, @name, @hash, 'Admin', 1, CURRENT_TIMESTAMP);
            """;
        await using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@username", Username);
        command.Parameters.AddWithValue("@name", FullName);
        command.Parameters.AddWithValue("@hash", hash);
        await command.ExecuteNonQueryAsync();
        await transaction.CommitAsync();

        await _audit.WriteAsync("Account", "Initial Admin Setup", "The first administrator account was created.");
        TempData["Message"] = "Administrator created. Please log in.";
        return RedirectToPage("Login");
    }

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    private bool IsDemoDeployment =>
        _environment.IsEnvironment("Demo")
        && _configuration.GetValue<bool>("DemoAccounts:Enabled");

    private async Task<int> UserCountAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand("SELECT COUNT(*) FROM users;", connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }
}
