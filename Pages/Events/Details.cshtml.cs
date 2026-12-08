
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Events;

public class EventParticipantRow
{
    public int ParticipantId { get; set; }
    public int MemberId { get; set; }
    public string MemberName { get; set; } = "";
    public string? MembershipNumber { get; set; }
    public string AttendanceStatus { get; set; } = "";
}

public class EventMemberOption
{
    public int MemberId { get; set; }
    public string MemberName { get; set; } = "";
}

public class DetailsModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public DetailsModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    public EventRow? Event { get; set; }

    public List<EventParticipantRow> Participants { get; set; } = [];
    public List<EventMemberOption> AvailableMembers { get; set; } = [];

    [BindProperty]
    public int SelectedMemberId { get; set; }

    public int PresentCount =>
        Participants.Count(p => p.AttendanceStatus == "Present");

    public int AbsentCount =>
        Participants.Count(p => p.AttendanceStatus == "Absent");

    public int RegisteredCount =>
        Participants.Count(p => p.AttendanceStatus == "Registered");

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "DefaultConnection was not found.");

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string eventSql = """
                 SELECT e.event_id, e.title, e.event_type, e.description,
                   e.start_datetime, e.end_datetime,
                   e.location, e.organizer, e.status,
                     e.capacity, e.registration_fee, e.registration_open,
                   COUNT(CASE WHEN p.attendance_status <> 'Cancelled' THEN 1 END) AS participant_count
            FROM church_events e
            LEFT JOIN event_participants p ON p.event_id = e.event_id
            WHERE e.event_id = @id
            GROUP BY e.event_id;
            """;

        await using (var command = new MySqlCommand(eventSql, connection))
        {
            command.Parameters.AddWithValue("@id", id);

            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return NotFound();

            Event = new EventRow
            {
                EventId = reader.GetInt32("event_id"),
                Title = reader.GetString("title"),
                EventType = reader.IsDBNull(reader.GetOrdinal("event_type")) ? null : reader.GetString("event_type"),
                Description = reader.IsDBNull(reader.GetOrdinal("description"))
                    ? null : reader.GetString("description"),
                StartDateTime = reader.GetDateTime("start_datetime"),
                EndDateTime = reader.IsDBNull(reader.GetOrdinal("end_datetime"))
                    ? null : reader.GetDateTime("end_datetime"),
                Location = reader.IsDBNull(reader.GetOrdinal("location"))
                    ? null : reader.GetString("location"),
                Organizer = reader.IsDBNull(reader.GetOrdinal("organizer"))
                    ? null : reader.GetString("organizer"),
                Status = reader.GetString("status"),
                Capacity = reader.IsDBNull(reader.GetOrdinal("capacity")) ? null : reader.GetInt32("capacity"),
                RegistrationFee = reader.GetDecimal("registration_fee"),
                RegistrationOpen = reader.GetBoolean("registration_open"),
                ParticipantCount = reader.GetInt32("participant_count")
            };
        }

        const string participantsSql = """
            SELECT p.participant_id, p.member_id,
                   CONCAT(m.first_name, ' ', m.last_name) AS member_name,
                   m.membership_number, p.attendance_status
            FROM event_participants p
            INNER JOIN members m ON m.member_id = p.member_id
            WHERE p.event_id = @id
            ORDER BY m.last_name, m.first_name;
            """;

        await using (var command = new MySqlCommand(participantsSql, connection))
        {
            command.Parameters.AddWithValue("@id", id);

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                Participants.Add(new EventParticipantRow
                {
                    ParticipantId = reader.GetInt32("participant_id"),
                    MemberId = reader.GetInt32("member_id"),
                    MemberName = reader.GetString("member_name"),
                    MembershipNumber = reader.IsDBNull(
                        reader.GetOrdinal("membership_number"))
                        ? null : reader.GetString("membership_number"),
                    AttendanceStatus = reader.GetString("attendance_status")
                });
            }
        }

        const string membersSql = """
            SELECT m.member_id,
                   CONCAT(m.first_name, ' ', m.last_name) AS member_name
            FROM members m
            WHERE m.membership_status = 'Active'
              AND NOT EXISTS (
                SELECT 1
                FROM event_participants
                WHERE event_id = @id
                  AND member_id = m.member_id
                  AND attendance_status <> 'Cancelled'
            )
            ORDER BY m.last_name, m.first_name;
            """;

        await using (var command = new MySqlCommand(membersSql, connection))
        {
            command.Parameters.AddWithValue("@id", id);

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                AvailableMembers.Add(new EventMemberOption
                {
                    MemberId = reader.GetInt32("member_id"),
                    MemberName = reader.GetString("member_name")
                });
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostRegisterAsync(int id)
    {
        if (SelectedMemberId <= 0)
        {
            TempData["Message"] = "Please select a member.";
            return RedirectToPage(new { id });
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        object? previousParticipant = null;
        try
        {
            int? capacity;
            bool registrationOpen;
            string? eventStatus;
            await using (var eventCommand = new MySqlCommand(
                "SELECT status, registration_open, capacity FROM church_events WHERE event_id=@id FOR UPDATE;",
                connection, transaction))
            {
                eventCommand.Parameters.AddWithValue("@id", id);
                await using var reader = await eventCommand.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();
                eventStatus = reader.GetString("status");
                registrationOpen = reader.GetBoolean("registration_open");
                capacity = reader.IsDBNull(reader.GetOrdinal("capacity")) ? null : reader.GetInt32("capacity");
            }
            if (eventStatus == "Cancelled" || !registrationOpen)
            {
                await transaction.RollbackAsync();
                TempData["Message"] = "Registration is closed for this event.";
                return RedirectToPage(new { id });
            }

            await using (var memberCommand = new MySqlCommand(
                "SELECT membership_status FROM members WHERE member_id=@memberId;", connection, transaction))
            {
                memberCommand.Parameters.AddWithValue("@memberId", SelectedMemberId);
                var memberStatus = await memberCommand.ExecuteScalarAsync();
                if (Convert.ToString(memberStatus) != "Active")
                {
                    await transaction.RollbackAsync();
                    TempData["Message"] = "Only active members can register for events.";
                    return RedirectToPage(new { id });
                }
            }

            await using (var duplicateCommand = new MySqlCommand(
                "SELECT COUNT(*) FROM event_participants WHERE event_id=@id AND member_id=@memberId AND attendance_status <> 'Cancelled';",
                connection, transaction))
            {
                duplicateCommand.Parameters.AddWithValue("@id", id);
                duplicateCommand.Parameters.AddWithValue("@memberId", SelectedMemberId);
                if (Convert.ToInt32(await duplicateCommand.ExecuteScalarAsync()) > 0)
                {
                    await transaction.RollbackAsync();
                    TempData["Message"] = "This member is already registered.";
                    return RedirectToPage(new { id });
                }
            }

            await using (var previous = new MySqlCommand(
                "SELECT attendance_status, registered_at FROM event_participants WHERE event_id=@id AND member_id=@memberId;",
                connection, transaction))
            {
                previous.Parameters.AddWithValue("@id", id);
                previous.Parameters.AddWithValue("@memberId", SelectedMemberId);
                await using var reader = await previous.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    previousParticipant = new
                    {
                        MemberId = SelectedMemberId,
                        Status = reader.GetString("attendance_status"),
                        RegisteredAt = ReadValue(reader, "registered_at")
                    };
                }
            }

            if (capacity.HasValue)
            {
                await using var countCommand = new MySqlCommand(
                    "SELECT COUNT(*) FROM event_participants WHERE event_id=@id AND attendance_status <> 'Cancelled';",
                    connection, transaction);
                countCommand.Parameters.AddWithValue("@id", id);
                if (Convert.ToInt32(await countCommand.ExecuteScalarAsync()) >= capacity.Value)
                {
                    await transaction.RollbackAsync();
                    TempData["Message"] = "This event has reached its participant capacity.";
                    return RedirectToPage(new { id });
                }
            }

            const string sql = """
                INSERT INTO event_participants (event_id, member_id, attendance_status)
                VALUES (@eventId, @memberId, 'Registered')
                ON DUPLICATE KEY UPDATE attendance_status='Registered';
                """;
            await using var command = new MySqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("@eventId", id);
            command.Parameters.AddWithValue("@memberId", SelectedMemberId);
            await command.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
        await _audit.WriteChangeAsync(
            "Event Participants",
            "Register",
            $"Registered member ID {SelectedMemberId} for event ID {id}.",
            id.ToString(),
            previousParticipant,
            new { MemberId = SelectedMemberId, Status = "Registered" });
        TempData["Message"] = "Member registered for the event.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostUpdateAttendanceAsync(
        int id, int participantId, string attendanceStatus)
    {
        var allowedStatuses = new[] { "Registered", "Present", "Absent", "Cancelled" };
        if (!allowedStatuses.Contains(attendanceStatus))
        {
            return BadRequest("Invalid attendance status.");
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        object? previousParticipant = null;
        int memberId = 0;
        try
        {
            const string eventSql = """
                SELECT status, capacity
                FROM church_events
                WHERE event_id = @id
                FOR UPDATE;
                """;
            int? capacity;
            await using (var eventCommand = new MySqlCommand(
                eventSql, connection, transaction))
            {
                eventCommand.Parameters.AddWithValue("@id", id);
                await using var reader = await eventCommand.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();

                if (reader.GetString("status") == "Cancelled")
                    return BadRequest("Cancelled events cannot receive attendance changes.");

                capacity = reader.IsDBNull(reader.GetOrdinal("capacity"))
                    ? null
                    : reader.GetInt32("capacity");
            }

            const string participantSql = """
                SELECT member_id, attendance_status, registered_at
                FROM event_participants
                WHERE participant_id = @participantId
                  AND event_id = @id
                FOR UPDATE;
                """;
            string previousStatus;
            await using (var participant = new MySqlCommand(
                participantSql, connection, transaction))
            {
                participant.Parameters.AddWithValue("@participantId", participantId);
                participant.Parameters.AddWithValue("@id", id);
                await using var reader = await participant.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();

                memberId = reader.GetInt32("member_id");
                previousStatus = reader.GetString("attendance_status");
                previousParticipant = new
                {
                    MemberId = memberId,
                    Status = previousStatus,
                    RegisteredAt = ReadValue(reader, "registered_at")
                };
            }

            if (attendanceStatus != "Cancelled"
                && previousStatus == "Cancelled"
                && capacity.HasValue)
            {
                await using var countCommand = new MySqlCommand(
                    """
                    SELECT COUNT(*)
                    FROM event_participants
                    WHERE event_id = @id
                      AND attendance_status <> 'Cancelled';
                    """,
                    connection,
                    transaction);
                countCommand.Parameters.AddWithValue("@id", id);
                var registeredCount = Convert.ToInt32(
                    await countCommand.ExecuteScalarAsync());
                if (registeredCount >= capacity.Value)
                {
                    await transaction.RollbackAsync();
                    return BadRequest("This event has reached its participant capacity.");
                }
            }

            const string updateSql = """
                UPDATE event_participants
                SET attendance_status = @status
                WHERE participant_id = @participantId
                  AND event_id = @eventId;
                """;
            await using var update = new MySqlCommand(
                updateSql, connection, transaction);
            update.Parameters.AddWithValue("@status", attendanceStatus);
            update.Parameters.AddWithValue("@participantId", participantId);
            update.Parameters.AddWithValue("@eventId", id);
            await update.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        await _audit.WriteChangeAsync(
            "Event Attendance",
            "Update",
            $"Changed event participant {participantId} to '{attendanceStatus}'.",
            participantId.ToString(),
            previousParticipant,
            new { MemberId = memberId, Status = attendanceStatus });
        TempData["Message"] = "Participant status updated.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostRemoveParticipantAsync(
        int id, int participantId)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string snapshotSql = """
            SELECT member_id, attendance_status, registered_at
            FROM event_participants
            WHERE participant_id = @participantId AND event_id = @id;
            """;
        object previousParticipant;
        await using (var snapshot = new MySqlCommand(snapshotSql, connection))
        {
            snapshot.Parameters.AddWithValue("@participantId", participantId);
            snapshot.Parameters.AddWithValue("@id", id);
            await using var reader = await snapshot.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return NotFound();

            previousParticipant = new
            {
                MemberId = reader.GetInt32("member_id"),
                Status = reader.GetString("attendance_status"),
                RegisteredAt = ReadValue(reader, "registered_at")
            };
        }

        const string sql = """
            DELETE FROM event_participants
            WHERE participant_id = @participantId
              AND event_id = @eventId;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@participantId", participantId);
        command.Parameters.AddWithValue("@eventId", id);

        if (await command.ExecuteNonQueryAsync() == 0)
            return NotFound();

        await _audit.WriteChangeAsync(
            "Event Participants",
            "Remove",
            $"Removed participant {participantId} from event ID {id}.",
            participantId.ToString(),
            previousParticipant,
            null);

        TempData["Message"] = "Participant removed from the event.";
        return RedirectToPage(new { id });
    }

    private static object? ReadValue(MySqlDataReader reader, string columnName)
    {
        var index = reader.GetOrdinal(columnName);
        return reader.IsDBNull(index) ? null : reader.GetValue(index);
    }
}
