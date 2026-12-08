
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Activities;

public class EditModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public EditModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    [BindProperty]
    public ActivityRow Activity { get; set; } = new();

    public List<SelectListItem> MemberOptions { get; set; } = [];
    public List<SelectListItem> ActivityTypes { get; set; } = [];

    public string? Message { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        return await LoadActivityAsync(id) ? Page() : NotFound();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            Activity.Organizer);
        ActivityTypes = await LoadActivityTypesAsync();

        if (string.IsNullOrWhiteSpace(Activity.Title) ||
            Activity.Title.Trim().Length > 150)
        {
            Message = "Enter an activity title (maximum 150 characters).";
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
            Message = "Select a valid activity status.";
            return Page();
        }

        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string snapshotSql = """
            SELECT activity_number, activity_type_id, expected_participants,
                   title, description, start_datetime, end_datetime,
                   location, organizer, status
            FROM church_activities
            WHERE activity_id = @id;
            """;
        object previousValue;
        await using (var snapshot = new MySqlCommand(snapshotSql, connection))
        {
            snapshot.Parameters.AddWithValue("@id", id);
            await using var reader = await snapshot.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return NotFound();

            previousValue = new
            {
                ActivityNumber = ReadValue(reader, "activity_number"),
                ActivityTypeId = ReadValue(reader, "activity_type_id"),
                ExpectedParticipants = ReadValue(reader, "expected_participants"),
                Title = ReadValue(reader, "title"),
                Description = ReadValue(reader, "description"),
                StartDateTime = ReadValue(reader, "start_datetime"),
                EndDateTime = ReadValue(reader, "end_datetime"),
                Location = ReadValue(reader, "location"),
                Organizer = ReadValue(reader, "organizer"),
                Status = ReadValue(reader, "status")
            };
        }

        const string sql = """
            UPDATE church_activities
            SET activity_type_id = @activityTypeId,
                expected_participants = @expectedParticipants,
                title = @title,
                description = @description,
                start_datetime = @start,
                end_datetime = @end,
                location = @location,
                organizer = @organizer,
                status = @status
            WHERE activity_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@activityTypeId",
            (object?)Activity.ActivityTypeId ?? DBNull.Value);
        command.Parameters.AddWithValue("@expectedParticipants",
            (object?)Activity.ExpectedParticipants ?? DBNull.Value);
        command.Parameters.AddWithValue("@title", Activity.Title.Trim());
        command.Parameters.AddWithValue("@description",
            string.IsNullOrWhiteSpace(Activity.Description)
                ? DBNull.Value : Activity.Description.Trim());
        command.Parameters.AddWithValue("@start", Activity.StartDateTime);
        command.Parameters.AddWithValue("@end",
            Activity.EndDateTime.HasValue
                ? Activity.EndDateTime.Value : DBNull.Value);
        command.Parameters.AddWithValue("@location",
            string.IsNullOrWhiteSpace(Activity.Location)
                ? DBNull.Value : Activity.Location.Trim());
        command.Parameters.AddWithValue("@organizer",
            string.IsNullOrWhiteSpace(Activity.Organizer)
                ? DBNull.Value : Activity.Organizer.Trim());
        command.Parameters.AddWithValue("@status", Activity.Status);

        int affected = await command.ExecuteNonQueryAsync();

        if (affected == 0)
        {
            await using var check = new MySqlCommand(
                "SELECT COUNT(*) FROM church_activities WHERE activity_id = @id;",
                connection);
            check.Parameters.AddWithValue("@id", id);

            if (Convert.ToInt32(await check.ExecuteScalarAsync()) == 0)
                return NotFound();
        }

        await _audit.WriteChangeAsync(
            "Activities",
            "Update",
            $"Updated activity '{Activity.Title.Trim()}'.",
            id.ToString(),
            previousValue,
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

        TempData["ActivityMessage"] = "Activity updated successfully.";
        return RedirectToPage("/Activities/Index");
    }

    private async Task<bool> LoadActivityAsync(int id)
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
                 SELECT activity_id, activity_number, activity_type_id,
                     expected_participants, title, description,
                   start_datetime, end_datetime,
                   location, organizer, status
            FROM church_activities
            WHERE activity_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return false;

        Activity = new ActivityRow
        {
            ActivityId = reader.GetInt32("activity_id"),
            ActivityNumber = reader.IsDBNull(reader.GetOrdinal("activity_number"))
                ? null : reader.GetString("activity_number"),
            ActivityTypeId = reader.IsDBNull(reader.GetOrdinal("activity_type_id"))
                ? null : reader.GetInt32("activity_type_id"),
            ExpectedParticipants = reader.IsDBNull(reader.GetOrdinal("expected_participants"))
                ? null : reader.GetInt32("expected_participants"),
            Title = reader.GetString("title"),
            Description = reader["description"] as string,
            StartDateTime = reader.GetDateTime("start_datetime"),
            EndDateTime = reader["end_datetime"] == DBNull.Value
                ? null : reader.GetDateTime("end_datetime"),
            Location = reader["location"] as string,
            Organizer = reader["organizer"] as string,
            Status = reader.GetString("status")
        };

        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            Activity.Organizer);
        ActivityTypes = await LoadActivityTypesAsync();

        return true;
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

    private static object? ReadValue(MySqlDataReader reader, string columnName)
    {
        var index = reader.GetOrdinal(columnName);
        return reader.IsDBNull(index) ? null : reader.GetValue(index);
    }
}
