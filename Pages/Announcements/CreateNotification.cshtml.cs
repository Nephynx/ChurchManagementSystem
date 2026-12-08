using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Announcements;

public class CreateNotificationModel : PageModel
{
    private readonly IConfiguration _configuration;

    public CreateNotificationModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    [BindProperty, Required, StringLength(150)]
    public string Title { get; set; } = "";

    [BindProperty, Required, StringLength(15000)]
    public string Message { get; set; } = "";

    public IActionResult OnGet() => Page();

    public async Task<IActionResult> OnPostAsync()
    {
        Title = Title?.Trim() ?? "";
        Message = Message?.Trim() ?? "";

        if (!ModelState.IsValid)
            return Page();

        var connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("The database connection string is missing.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var recipientCount = await NotificationService.CreateForActiveUsersAsync(
            connection,
            transaction,
            Title,
            Message);

        await transaction.CommitAsync();

        TempData["AnnouncementMessage"] = recipientCount == 0
            ? "No active user accounts were found, so no notification was sent."
            : $"Notification sent to {recipientCount} active user account(s).";
        TempData["AnnouncementMessageType"] = recipientCount == 0 ? "warning" : "success";

        return RedirectToPage("/Announcements/Index");
    }
}
