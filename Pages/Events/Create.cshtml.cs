
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;
using System.ComponentModel.DataAnnotations;

namespace ChurchOrganizationSystem.Pages.Events;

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
    public EventInput Event { get; set; } = new();

    public List<SelectListItem> MemberOptions { get; set; } = [];

    public class EventInput
    {
        [Required, StringLength(150)]
        public string Title { get; set; } = "";

        [StringLength(100)]
        public string? EventType { get; set; }

        public string? Description { get; set; }

        [Required]
        public DateTime StartDateTime { get; set; } = DateTime.Now;

        public DateTime? EndDateTime { get; set; }

        public string? Location { get; set; }
        public string? Organizer { get; set; }

        [Range(1, int.MaxValue)]
        public int? Capacity { get; set; }

        [Range(typeof(decimal), "0", "9999999999")]
        public decimal RegistrationFee { get; set; }

        public bool RegistrationOpen { get; set; } = true;

        [Required]
        public string Status { get; set; } = "Scheduled";
    }

    public async Task OnGetAsync()
    {
        MemberOptions = await MemberNameOptions.LoadAsync(_configuration);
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

        const string sql = """
            INSERT INTO church_events
                (title, event_type, description, start_datetime, end_datetime,
                 location, organizer, capacity, registration_fee,
                 registration_open, status)
            VALUES
                (@title, @eventType, @description, @start, @end,
                 @location, @organizer, @capacity, @registrationFee,
                 @registrationOpen, @status);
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

        await command.ExecuteNonQueryAsync();
        await _audit.WriteChangeAsync(
            "Events",
            "Create",
            $"Created event '{Event.Title.Trim()}'.",
            command.LastInsertedId.ToString(),
            null,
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

        TempData["Message"] = "Event created successfully.";
        return RedirectToPage("Index");
    }
}
