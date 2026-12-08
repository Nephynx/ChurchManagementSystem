
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Public;

public class AnnouncementsModel : PageModel
{
    private readonly IConfiguration _configuration;

    public AnnouncementsModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'DefaultConnection' was not found.");

    public class PublicAnnouncement
    {
        public string Title { get; set; } = "";
        public string Content { get; set; } = "";
        public string? Author { get; set; }
        public DateTime? PublishDate { get; set; }
    }

    public class UpcomingEvent
    {
        public string Title { get; set; } = "";
        public string? Description { get; set; }
        public DateTime StartDateTime { get; set; }
        public DateTime? EndDateTime { get; set; }
        public string? Location { get; set; }
        public string? Organizer { get; set; }
    }

    public List<PublicAnnouncement> Announcements { get; set; } = [];
    public List<UpcomingEvent> UpcomingEvents { get; set; } = [];

    public async Task OnGetAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string announcementSql = """
            SELECT title, content, author, publish_date
            FROM church_announcements
            WHERE status = 'Published'
              AND (publish_date IS NULL OR publish_date <= NOW())
            ORDER BY COALESCE(publish_date, created_at) DESC;
            """;

        await using (var command =
            new MySqlCommand(announcementSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                Announcements.Add(new PublicAnnouncement
                {
                    Title = reader.GetString("title"),
                    Content = reader.GetString("content"),
                    Author = reader.IsDBNull(reader.GetOrdinal("author"))
                        ? null
                        : reader.GetString("author"),
                    PublishDate = reader.IsDBNull(
                        reader.GetOrdinal("publish_date"))
                        ? null
                        : reader.GetDateTime("publish_date")
                });
            }
        }

        const string eventSql = """
            SELECT title, description, start_datetime,
                   end_datetime, location, organizer
            FROM church_activities
            WHERE status = 'Scheduled'
              AND start_datetime >= NOW()
            ORDER BY start_datetime ASC;
            """;

        await using (var command =
            new MySqlCommand(eventSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                UpcomingEvents.Add(new UpcomingEvent
                {
                    Title = reader.GetString("title"),
                    Description = reader.IsDBNull(
                        reader.GetOrdinal("description"))
                        ? null
                        : reader.GetString("description"),
                    StartDateTime = reader.GetDateTime("start_datetime"),
                    EndDateTime = reader.IsDBNull(
                        reader.GetOrdinal("end_datetime"))
                        ? null
                        : reader.GetDateTime("end_datetime"),
                    Location = reader.IsDBNull(
                        reader.GetOrdinal("location"))
                        ? null
                        : reader.GetString("location"),
                    Organizer = reader.IsDBNull(
                        reader.GetOrdinal("organizer"))
                        ? null
                        : reader.GetString("organizer")
                });
            }
        }
    }
}
