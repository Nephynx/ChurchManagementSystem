
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Announcements;

public class DeleteModel : PageModel
{
    private readonly IConfiguration _configuration;

    public DeleteModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public AnnouncementRow Announcement { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id)
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT announcement_id, title, content, author,
                   status, publish_date, created_at
            FROM church_announcements
            WHERE announcement_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        Announcement = new AnnouncementRow
        {
            AnnouncementId = reader.GetInt32("announcement_id"),
            Title = reader.GetString("title"),
            Content = reader.GetString("content"),
            Author = reader["author"] as string,
            Status = reader.GetString("status"),
            PublishDate = reader["publish_date"] == DBNull.Value
                ? null
                : reader.GetDateTime("publish_date"),
            CreatedAt = reader.GetDateTime("created_at")
        };

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            DELETE FROM church_announcements
            WHERE announcement_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        int affectedRows = await command.ExecuteNonQueryAsync();

        if (affectedRows == 0)
            return NotFound();

        TempData["AnnouncementMessage"] = "Notice deleted successfully.";
        return RedirectToPage("/Announcements/Index");
    }
}
