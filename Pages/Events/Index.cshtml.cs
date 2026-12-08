using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Events;

public class EventRow
{
    public int EventId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DateTime StartDateTime { get; set; }
    public DateTime? EndDateTime { get; set; }
    public string? Location { get; set; }
    public string? Organizer { get; set; }
    public string Status { get; set; } = "";
    public string? EventType { get; set; }
    public int? Capacity { get; set; }
    public decimal RegistrationFee { get; set; }
    public bool RegistrationOpen { get; set; }
    public int ParticipantCount { get; set; }
}

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public IndexModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    public List<EventRow> Events { get; set; } = [];

    [BindProperty(SupportsGet = true)]
    public string Search { get; set; } = "";

    public async Task OnGetAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT e.event_id, e.title, e.event_type, e.description, e.start_datetime,
                   e.end_datetime, e.location, e.organizer, e.status,
                   e.capacity, e.registration_fee, e.registration_open,
                   COUNT(CASE WHEN p.attendance_status <> 'Cancelled' THEN 1 END) AS participant_count
            FROM church_events e
            LEFT JOIN event_participants p ON p.event_id = e.event_id
            WHERE (@search = '' OR e.title LIKE @pattern
                   OR COALESCE(e.location, '') LIKE @pattern
                   OR e.status LIKE @pattern)
            GROUP BY e.event_id, e.title, e.description, e.start_datetime,
                     e.end_datetime, e.location, e.organizer, e.status,
                     e.event_type, e.capacity, e.registration_fee, e.registration_open
            ORDER BY e.start_datetime DESC;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@search", Search.Trim());
        command.Parameters.AddWithValue("@pattern", $"%{Search.Trim()}%");

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            Events.Add(new EventRow
            {
                EventId = reader.GetInt32("event_id"),
                Title = reader.GetString("title"),
                Description = reader.IsDBNull(reader.GetOrdinal("description")) ? null : reader.GetString("description"),
                StartDateTime = reader.GetDateTime("start_datetime"),
                EndDateTime = reader.IsDBNull(reader.GetOrdinal("end_datetime")) ? null : reader.GetDateTime("end_datetime"),
                Location = reader.IsDBNull(reader.GetOrdinal("location")) ? null : reader.GetString("location"),
                Organizer = reader.IsDBNull(reader.GetOrdinal("organizer")) ? null : reader.GetString("organizer"),
                Status = reader.GetString("status"),
                EventType = reader.IsDBNull(reader.GetOrdinal("event_type")) ? null : reader.GetString("event_type"),
                Capacity = reader.IsDBNull(reader.GetOrdinal("capacity")) ? null : reader.GetInt32("capacity"),
                RegistrationFee = reader.GetDecimal("registration_fee"),
                RegistrationOpen = reader.GetBoolean("registration_open"),
                ParticipantCount = Convert.ToInt32(reader["participant_count"])
            });
        }
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        object? eventSnapshot = null;
        var participantSnapshots = new List<object>();

        try
        {
            const string eventSql = """
                SELECT title, event_type, start_datetime, end_datetime,
                       location, organizer, capacity, registration_fee,
                       registration_open, status
                FROM church_events
                WHERE event_id = @id
                FOR UPDATE;
                """;
            await using (var readEvent = new MySqlCommand(eventSql, connection, transaction))
            {
                readEvent.Parameters.AddWithValue("@id", id);
                await using var reader = await readEvent.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();

                eventSnapshot = new
                {
                    Title = ReadValue(reader, "title"),
                    EventType = ReadValue(reader, "event_type"),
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

            const string participantsSql = """
                SELECT participant_id, member_id, attendance_status, registered_at
                FROM event_participants
                WHERE event_id = @id
                ORDER BY participant_id;
                """;
            await using (var readParticipants = new MySqlCommand(participantsSql, connection, transaction))
            {
                readParticipants.Parameters.AddWithValue("@id", id);
                await using var reader = await readParticipants.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    participantSnapshots.Add(new
                    {
                        ParticipantId = reader.GetInt32("participant_id"),
                        MemberId = reader.GetInt32("member_id"),
                        Status = reader.GetString("attendance_status"),
                        RegisteredAt = ReadValue(reader, "registered_at")
                    });
                }
            }

            await using (var child = new MySqlCommand(
                "DELETE FROM event_participants WHERE event_id=@id;", connection, transaction))
            {
                child.Parameters.AddWithValue("@id", id);
                await child.ExecuteNonQueryAsync();
            }

            await using var parent = new MySqlCommand(
                "DELETE FROM church_events WHERE event_id=@id;", connection, transaction);
            parent.Parameters.AddWithValue("@id", id);
            var affected = await parent.ExecuteNonQueryAsync();

            if (affected == 0)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        await _audit.WriteChangeAsync(
            "Events",
            "Delete",
            $"Deleted event ID {id} and its participant registrations.",
            id.ToString(),
            new { Event = eventSnapshot, Participants = participantSnapshots },
            null);
        TempData["Message"] = "Event and its participant registrations were deleted.";
        return RedirectToPage();
    }

    private static object? ReadValue(MySqlDataReader reader, string columnName)
    {
        var index = reader.GetOrdinal(columnName);
        return reader.IsDBNull(index) ? null : reader.GetValue(index);
    }
}
