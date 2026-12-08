
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Announcements;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    public IndexModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "The database connection string was not found.");

    public List<AnnouncementRow> Announcements { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? StatusFilter { get; set; }

    public async Task OnGetAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT announcement_id, title, content, author,
                   status, publish_date, created_at
            FROM church_announcements
            WHERE (@search IS NULL
                   OR title LIKE @pattern
                   OR content LIKE @pattern
                   OR author LIKE @pattern)
              AND (@status = 'All' OR status = @status)
            ORDER BY
                CASE status
                    WHEN 'Published' THEN 1
                    WHEN 'Draft' THEN 2
                    ELSE 3
                END,
                COALESCE(publish_date, created_at) DESC,
                announcement_id DESC;
            """;

        await using var command = new MySqlCommand(sql, connection);
        var search = string.IsNullOrWhiteSpace(Search)
            ? null
            : Search.Trim();
        var status = string.IsNullOrWhiteSpace(StatusFilter)
            ? "All"
            : StatusFilter;

        command.Parameters.AddWithValue("@search",
            search is null ? DBNull.Value : search);
        command.Parameters.AddWithValue("@pattern",
            search is null ? DBNull.Value : $"%{search}%");
        command.Parameters.AddWithValue("@status", status);

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            Announcements.Add(new AnnouncementRow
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
            });
        }
    }
}
