
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Announcements;

public class EditModel : PageModel
{
    private readonly IConfiguration _configuration;

    public EditModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'DefaultConnection' was not found.");

    [BindProperty]
    public int AnnouncementId { get; set; }

    [BindProperty]
    public string Title { get; set; } = "";

    [BindProperty]
    public string AnnouncementContent { get; set; } = "";

    [BindProperty]
    public string? Author { get; set; }

    [BindProperty]
    public string Status { get; set; } = "Draft";

    [BindProperty]
    public DateTime? PublishDate { get; set; }

    public List<SelectListItem> MemberOptions { get; set; } = [];

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT announcement_id, title, content, author, status, publish_date
            FROM church_announcements
            WHERE announcement_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        AnnouncementId = reader.GetInt32("announcement_id");
        Title = reader.GetString("title");
        AnnouncementContent = reader.GetString("content");
        Author = reader.IsDBNull(reader.GetOrdinal("author"))
            ? null
            : reader.GetString("author");
        Status = reader.GetString("status");
        PublishDate = reader.IsDBNull(reader.GetOrdinal("publish_date"))
            ? null
            : reader.GetDateTime("publish_date");

        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            Author);

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        Title = Title.Trim();
        AnnouncementContent = AnnouncementContent.Trim();
        Author = Author?.Trim();
        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            Author);

        if (string.IsNullOrWhiteSpace(Title) || Title.Length > 200)
            ModelState.AddModelError(nameof(Title),
                "Enter a title of no more than 200 characters.");

        if (string.IsNullOrWhiteSpace(AnnouncementContent))
            ModelState.AddModelError(nameof(AnnouncementContent),
                "Notice content is required.");

        if (AnnouncementContent.Length > 60000)
            ModelState.AddModelError(nameof(AnnouncementContent),
                "Notice content is too long.");

        if (Author?.Length > 150)
            ModelState.AddModelError(nameof(Author),
                "The author name cannot exceed 150 characters.");

        if (Status is not ("Draft" or "Published" or "Archived"))
            ModelState.AddModelError(nameof(Status),
                "Choose a valid announcement status.");

        if (!ModelState.IsValid)
            return Page();

        if (Status == "Published" && PublishDate is null)
            PublishDate = DateTime.Now;

        if (Status != "Published")
            PublishDate = null;

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        const string currentStatusSql = """
            SELECT status
            FROM church_announcements
            WHERE announcement_id = @id
            FOR UPDATE;
            """;
        await using (var currentStatusCommand =
            new MySqlCommand(currentStatusSql, connection, transaction))
        {
            currentStatusCommand.Parameters.AddWithValue("@id", id);
            var currentStatus = Convert.ToString(
                await currentStatusCommand.ExecuteScalarAsync());
            if (currentStatus is null)
                return NotFound();

            var shouldNotify = currentStatus != "Published"
                && Status == "Published"
                && PublishDate is DateTime publishDate
                && publishDate <= DateTime.Now;

            const string sql = """
                UPDATE church_announcements
                SET title = @title,
                    content = @content,
                    author = @author,
                    status = @status,
                    publish_date = @publishDate
                WHERE announcement_id = @id;
                """;

            await using var command = new MySqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("@title", Title);
            command.Parameters.AddWithValue("@content", AnnouncementContent);
            command.Parameters.AddWithValue(
                "@author",
                string.IsNullOrWhiteSpace(Author)
                    ? DBNull.Value
                    : Author);
            command.Parameters.AddWithValue("@status", Status);
            command.Parameters.AddWithValue(
                "@publishDate",
                PublishDate.HasValue
                    ? (object)PublishDate.Value
                    : DBNull.Value);
            command.Parameters.AddWithValue("@id", id);
            await command.ExecuteNonQueryAsync();

            if (shouldNotify)
            {
                await NotificationService.CreateForActiveUsersAsync(
                    connection,
                    transaction,
                    "New church notice",
                    $"The notice \"{Title}\" has been published. Open Public Notices to read it.");
            }
        }

        await transaction.CommitAsync();

        TempData["AnnouncementMessage"] = "Notice updated successfully.";
        return RedirectToPage("/Announcements/Index");
    }
}
