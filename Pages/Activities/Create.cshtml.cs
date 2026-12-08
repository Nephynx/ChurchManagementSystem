
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Activities;

public class CreateModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public CreateModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    [BindProperty]
    public ActivityRow Activity { get; set; } = new();

    public string? Message { get; set; }

    public List<SelectListItem> MemberOptions { get; set; } = [];
    public List<SelectListItem> ActivityTypes { get; set; } = [];

    public async Task OnGetAsync()
    {
        Activity.StartDateTime = DateTime.Now;
        Activity.Status = "Scheduled";
        MemberOptions = await MemberNameOptions.LoadAsync(_configuration);
        ActivityTypes = await LoadActivityTypesAsync();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            Activity.Organizer);
        ActivityTypes = await LoadActivityTypesAsync();

        if (string.IsNullOrWhiteSpace(Activity.Title))
        {
            Message = "Activity title is required.";
            return Page();
        }

        if (!Activity.ActivityTypeId.HasValue || Activity.ActivityTypeId <= 0)
        {
            Message = "Select an activity type.";
            return Page();
        }

        if (Activity.Title.Trim().Length > 150)
        {
            Message = "Activity title cannot exceed 150 characters.";
            return Page();
        }

        if (Activity.EndDateTime.HasValue &&
            Activity.EndDateTime.Value < Activity.StartDateTime)
        {
            Message = "The end date and time cannot be earlier than the start.";
            return Page();
        }

        if (Activity.ExpectedParticipants < 0)
        {
            Message = "Expected participants cannot be negative.";
            return Page();
        }

        if (Activity.Description?.Length > 5000 ||
            Activity.Location?.Length > 255 ||
            Activity.Organizer?.Length > 150)
        {
            Message = "One or more fields exceed the allowed length.";
            return Page();
        }

        if (Activity.Status is not ("Planned" or "Scheduled" or "Ongoing" or "Completed" or "Cancelled"))
        {
            Activity.Status = "Scheduled";
        }

        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        const string sql = """
            INSERT INTO church_activities
                (activity_number, activity_type_id, expected_participants,
                 title, description, start_datetime, end_datetime,
                 location, organizer, status)
            VALUES
                (@activityNumber, @activityTypeId, @expectedParticipants,
                 @title, @description, @start, @end,
                 @location, @organizer, @status);
            """;

        await using var command = new MySqlCommand(sql, connection);

        Activity.ActivityNumber = $"ACT-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..30];
        command.Parameters.AddWithValue("@activityNumber", Activity.ActivityNumber);
        command.Parameters.AddWithValue("@activityTypeId", Activity.ActivityTypeId);
        command.Parameters.AddWithValue("@expectedParticipants",
            (object?)Activity.ExpectedParticipants ?? DBNull.Value);
        command.Parameters.AddWithValue("@title", Activity.Title.Trim());
        command.Parameters.AddWithValue(
            "@description",
            string.IsNullOrWhiteSpace(Activity.Description)
                ? DBNull.Value : Activity.Description.Trim());
        command.Parameters.AddWithValue("@start", Activity.StartDateTime);
        command.Parameters.AddWithValue(
            "@end",
            Activity.EndDateTime.HasValue
                ? Activity.EndDateTime.Value : DBNull.Value);
        command.Parameters.AddWithValue(
            "@location",
            string.IsNullOrWhiteSpace(Activity.Location)
                ? DBNull.Value : Activity.Location.Trim());
        command.Parameters.AddWithValue(
            "@organizer",
            string.IsNullOrWhiteSpace(Activity.Organizer)
                ? DBNull.Value : Activity.Organizer.Trim());
        command.Parameters.AddWithValue("@status", Activity.Status);

        await command.ExecuteNonQueryAsync();
        var activityId = command.LastInsertedId;
        await _audit.WriteChangeAsync(
            "Activities",
            "Create",
            $"Created activity '{Activity.Title.Trim()}'.",
            activityId.ToString(),
            null,
            new
            {
                Activity.ActivityNumber,
                Activity.ActivityTypeId,
                Activity.ExpectedParticipants,
                Title = Activity.Title.Trim(),
                Activity.Description,
                Activity.StartDateTime,
                Activity.EndDateTime,
                Activity.Location,
                Activity.Organizer,
                Activity.Status
            });

        TempData["ActivityMessage"] = "Activity created successfully.";

        return RedirectToPage("/Activities/Index");
    }

    private async Task<List<SelectListItem>> LoadActivityTypesAsync()
    {
        var items = new List<SelectListItem>();
        string connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("The database connection string is missing.");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        const string sql = "SELECT activity_type_id, type_name FROM activity_types WHERE is_active = 1 ORDER BY type_name;";
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new SelectListItem
            {
                Value = reader.GetInt32("activity_type_id").ToString(),
                Text = reader.GetString("type_name")
            });
        }
        return items;
    }
}
