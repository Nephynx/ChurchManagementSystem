
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Announcements;

public class CreateModel : PageModel
{
    private readonly IConfiguration _configuration;

    public CreateModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    [BindProperty]
    public AnnouncementRow Announcement { get; set; } = new();

    public List<SelectListItem> MemberOptions { get; set; } = [];

    public async Task OnGetAsync()
    {
        Announcement.Status = "Draft";
        MemberOptions = await MemberNameOptions.LoadAsync(_configuration);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var announcement = Announcement ?? new AnnouncementRow();
        Announcement = announcement;
        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            announcement.Author);

        if (string.IsNullOrWhiteSpace(announcement.Title))
            ModelState.AddModelError("Announcement.Title", "Title is required.");
        else if (announcement.Title.Trim().Length > 200)
            ModelState.AddModelError("Announcement.Title", "Title cannot exceed 200 characters.");

        if (string.IsNullOrWhiteSpace(announcement.Content))
            ModelState.AddModelError("Announcement.Content", "Content is required.");

        if (announcement.Content?.Length > 60000)
            ModelState.AddModelError("Announcement.Content", "Content is too long.");

        if (announcement.Author?.Length > 150)
            ModelState.AddModelError("Announcement.Author", "Author cannot exceed 150 characters.");

        if (announcement.Status is not ("Draft" or "Published" or "Archived"))
            ModelState.AddModelError("Announcement.Status", "Select a valid status.");

        if (!ModelState.IsValid)
            return Page();

        if (announcement.Status == "Published" && announcement.PublishDate is null)
            announcement.PublishDate = DateTime.Now;

        if (announcement.Status != "Published")
            announcement.PublishDate = null;

        var content = announcement.Content
            ?? throw new InvalidOperationException("Announcement content is required.");

        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            INSERT INTO church_announcements
                (title, content, author, status, publish_date)
            VALUES
                (@title, @content, @author, @status, @publishDate);
            """;

        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@title", announcement.Title.Trim());
        command.Parameters.AddWithValue("@content", content.Trim());
        command.Parameters.AddWithValue(
            "@author",
            string.IsNullOrWhiteSpace(announcement.Author)
                ? DBNull.Value
                : announcement.Author.Trim());
        command.Parameters.AddWithValue("@status", announcement.Status);
        command.Parameters.AddWithValue(
            "@publishDate",
            announcement.PublishDate.HasValue
                ? (object)announcement.PublishDate.Value
                : DBNull.Value);

        await command.ExecuteNonQueryAsync();

        if (announcement.Status == "Published"
            && announcement.PublishDate is DateTime publishDate
            && publishDate <= DateTime.Now)
        {
            await NotificationService.CreateForActiveUsersAsync(
                connection,
                transaction,
                "New church notice",
                $"The notice \"{announcement.Title.Trim()}\" has been published. Open Public Notices to read it.");
        }

        await transaction.CommitAsync();

        TempData["AnnouncementMessage"] = "Notice created successfully.";
        return RedirectToPage("/Announcements/Index");
    }
}
