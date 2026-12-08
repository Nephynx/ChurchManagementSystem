
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Activities;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    public IndexModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public List<ActivityRow> Activities { get; set; } = new();

    [BindProperty(SupportsGet = true)] public string Search { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string StatusFilter { get; set; } = "";
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }
    [BindProperty(SupportsGet = true)] public string ViewMode { get; set; } = "list";
    [BindProperty(SupportsGet = true)] public DateTime? Month { get; set; }

    public List<CalendarDay> CalendarDays { get; set; } = [];
    public DateTime CalendarMonth => new((Month ?? DateTime.Today).Year, (Month ?? DateTime.Today).Month, 1);

    public class CalendarDay
    {
        public DateTime Date { get; set; }
        public bool IsInMonth { get; set; }
        public List<ActivityRow> Activities { get; set; } = [];
    }

    public async Task OnGetAsync()
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        const string sql = """
                     SELECT a.activity_id, a.activity_number, a.activity_type_id,
                     t.type_name AS activity_type_name,
                         a.expected_participants,
                     a.title, a.description, a.start_datetime,
                     a.end_datetime, a.location, a.organizer, a.status
                                 FROM church_activities a
                 LEFT JOIN activity_types t ON t.activity_type_id = a.activity_type_id
                                 WHERE (@search = '' OR a.title LIKE @pattern
                                                OR COALESCE(a.description, '') LIKE @pattern
                                                OR COALESCE(a.location, '') LIKE @pattern)
                                     AND (@status = '' OR a.status = @status)
                                     AND (@fromDate IS NULL OR DATE(a.start_datetime) >= @fromDate)
                                     AND (@toDate IS NULL OR DATE(a.start_datetime) <= @toDate)
                                 ORDER BY a.start_datetime DESC;
            """;

        await using var command =
            new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@search", Search.Trim());
        command.Parameters.AddWithValue("@pattern", $"%{Search.Trim()}%");
        command.Parameters.AddWithValue("@status", StatusFilter);
        command.Parameters.AddWithValue("@fromDate", From.HasValue ? From.Value.Date : DBNull.Value);
        command.Parameters.AddWithValue("@toDate", To.HasValue ? To.Value.Date : DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            Activities.Add(new ActivityRow
            {
                ActivityId = reader.GetInt32("activity_id"),
                ActivityNumber = reader.IsDBNull(reader.GetOrdinal("activity_number"))
                    ? null : reader.GetString("activity_number"),
                ActivityTypeId = reader.IsDBNull(reader.GetOrdinal("activity_type_id"))
                    ? null : reader.GetInt32("activity_type_id"),
                ExpectedParticipants = reader.IsDBNull(reader.GetOrdinal("expected_participants"))
                    ? null : reader.GetInt32("expected_participants"),
                ActivityTypeName = reader.IsDBNull(reader.GetOrdinal("activity_type_name"))
                    ? null : reader.GetString("activity_type_name"),
                Title = reader.GetString("title"),
                Description = reader["description"] as string,
                StartDateTime = reader.GetDateTime("start_datetime"),
                EndDateTime = reader["end_datetime"] == DBNull.Value
                    ? null
                    : reader.GetDateTime("end_datetime"),
                Location = reader["location"] as string,
                Organizer = reader["organizer"] as string,
                Status = reader.GetString("status")
            });
        }

        if (ViewMode == "calendar")
            BuildCalendar();
    }

    private void BuildCalendar()
    {
        var firstDay = CalendarMonth;
        var start = firstDay.AddDays(-(((int)firstDay.DayOfWeek + 6) % 7));
        for (var offset = 0; offset < 42; offset++)
        {
            var date = start.AddDays(offset);
            CalendarDays.Add(new CalendarDay
            {
                Date = date,
                IsInMonth = date.Month == firstDay.Month,
                Activities = Activities.Where(item => item.StartDateTime.Date == date.Date).ToList()
            });
        }
    }
}
