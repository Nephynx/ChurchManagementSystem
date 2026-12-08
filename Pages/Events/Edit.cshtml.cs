
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;
using System.ComponentModel.DataAnnotations;

namespace ChurchOrganizationSystem.Pages.Events;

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
    public EventInput Event { get; set; } = new();

    public List<SelectListItem> MemberOptions { get; set; } = [];

    public class EventInput
    {
        public int EventId { get; set; }

        [Required, StringLength(150)]
        public string Title { get; set; } = "";

        [StringLength(100)]
        public string? EventType { get; set; }

        public string? Description { get; set; }

        [Required]
        public DateTime StartDateTime { get; set; }

        public DateTime? EndDateTime { get; set; }
        public string? Location { get; set; }
        public string? Organizer { get; set; }

        [Range(1, int.MaxValue)]
        public int? Capacity { get; set; }

        [Range(typeof(decimal), "0", "9999999999")]
        public decimal RegistrationFee { get; set; }

        public bool RegistrationOpen { get; set; }

        [Required]
        public string Status { get; set; } = "Scheduled";
    }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "DefaultConnection was not found.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT event_id, title, event_type, description, start_datetime,
                   end_datetime, location, organizer, capacity,
                   registration_fee, registration_open, status
            FROM church_events
            WHERE event_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        Event = new EventInput
        {
            EventId = reader.GetInt32("event_id"),
            Title = reader.GetString("title"),
            EventType = reader.IsDBNull(reader.GetOrdinal("event_type"))
                ? null : reader.GetString("event_type"),
            Description = reader.IsDBNull(reader.GetOrdinal("description"))
                ? null : reader.GetString("description"),
            StartDateTime = reader.GetDateTime("start_datetime"),
            EndDateTime = reader.IsDBNull(reader.GetOrdinal("end_datetime"))
                ? null : reader.GetDateTime("end_datetime"),
            Location = reader.IsDBNull(reader.GetOrdinal("location"))
                ? null : reader.GetString("location"),
            Organizer = reader.IsDBNull(reader.GetOrdinal("organizer"))
                ? null : reader.GetString("organizer"),
            Capacity = reader.IsDBNull(reader.GetOrdinal("capacity")) ? null : reader.GetInt32("capacity"),
            RegistrationFee = reader.GetDecimal("registration_fee"),
            RegistrationOpen = reader.GetBoolean("registration_open"),
            Status = reader.GetString("status")
        };

        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            Event.Organizer);

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            Event.Organizer);

        if (Event.EndDateTime.HasValue &&
            Event.EndDateTime.Value < Event.StartDateTime)
        {
            ModelState.AddModelError(
                "Event.EndDateTime",
                "The end date and time cannot be earlier than the start.");
        }

        if (!new[] { "Scheduled", "Completed", "Cancelled" }
            .Contains(Event.Status))
        {
            ModelState.AddModelError("Event.Status", "Invalid event status.");
        }

        if (!ModelState.IsValid)
            return Page();

        var connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "DefaultConnection was not found.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string snapshotSql = """
            SELECT title, event_type, description, start_datetime, end_datetime,
                   location, organizer, capacity, registration_fee,
                   registration_open, status
            FROM church_events
            WHERE event_id = @id;
            """;
        object previousValue;
        await using (var snapshot = new MySqlCommand(snapshotSql, connection))
        {
            snapshot.Parameters.AddWithValue("@id", Event.EventId);
            await using var reader = await snapshot.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return NotFound();

            previousValue = new
            {
                Title = ReadValue(reader, "title"),
                EventType = ReadValue(reader, "event_type"),
                Description = ReadValue(reader, "description"),
                StartDateTime = ReadValue(reader, "start_datetime"),
                EndDateTime = ReadValue(reader, "end_datetime"),
                Location = ReadValue(reader, "location"),
                Organizer = ReadValue(reader, "organizer"),
                Capacity = ReadValue(reader, "capacity"),
                RegistrationFee = ReadValue(reader, "registration_fee"),
                RegistrationOpen = ReadValue(reader, "registration_open"),
                Status = ReadValue(reader, "status")
            };
        }

        const string sql = """
            UPDATE church_events
            SET title = @title,
                event_type = @eventType,
                description = @description,
                start_datetime = @start,
                end_datetime = @end,
                location = @location,
                organizer = @organizer,
                capacity = @capacity,
                registration_fee = @registrationFee,
                registration_open = @registrationOpen,
                status = @status
            WHERE event_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@title", Event.Title.Trim());
        command.Parameters.AddWithValue("@eventType", (object?)Event.EventType?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("@description",
            (object?)Event.Description ?? DBNull.Value);
        command.Parameters.AddWithValue("@start", Event.StartDateTime);
        command.Parameters.AddWithValue("@end",
            (object?)Event.EndDateTime ?? DBNull.Value);
        command.Parameters.AddWithValue("@location",
            (object?)Event.Location ?? DBNull.Value);
        command.Parameters.AddWithValue("@organizer",
            (object?)Event.Organizer ?? DBNull.Value);
        command.Parameters.AddWithValue("@capacity", (object?)Event.Capacity ?? DBNull.Value);
        command.Parameters.AddWithValue("@registrationFee", Event.RegistrationFee);
        command.Parameters.AddWithValue("@registrationOpen", Event.RegistrationOpen);
        command.Parameters.AddWithValue("@status", Event.Status);
        command.Parameters.AddWithValue("@id", Event.EventId);

        await command.ExecuteNonQueryAsync();

        await _audit.WriteChangeAsync(
            "Events",
            "Update",
            $"Updated event '{Event.Title.Trim()}'.",
            Event.EventId.ToString(),
            previousValue,
            new
            {
                Title = Event.Title.Trim(),
                Event.EventType,
                Event.Description,
                Event.StartDateTime,
                Event.EndDateTime,
                Event.Location,
                Event.Organizer,
                Event.Capacity,
                Event.RegistrationFee,
                Event.RegistrationOpen,
                Event.Status
            });

        TempData["Message"] = "Event updated successfully.";
        return RedirectToPage("Details", new { id = Event.EventId });
    }

    private static object? ReadValue(MySqlDataReader reader, string columnName)
    {
        var index = reader.GetOrdinal(columnName);
        return reader.IsDBNull(index) ? null : reader.GetValue(index);
    }
}
