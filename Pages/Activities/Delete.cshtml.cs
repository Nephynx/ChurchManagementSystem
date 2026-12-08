
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Activities;

public class DeleteModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public DeleteModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    public ActivityRow? Activity { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        return await LoadAsync(id) ? Page() : NotFound();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        ActivityRow? activitySnapshot = null;
        var participants = new List<object>();
        var attendance = new List<object>();

        try
        {
            activitySnapshot = await LoadForDeleteAsync(
                connection, transaction, id);
            if (activitySnapshot is null)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            const string participantsSql = """
                SELECT member_id, status, registered_at
                FROM activity_participants
                WHERE activity_id = @id
                ORDER BY member_id;
                """;
            await using (var command = new MySqlCommand(participantsSql, connection, transaction))
            {
                command.Parameters.AddWithValue("@id", id);
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    participants.Add(new
                    {
                        MemberId = reader.GetInt32("member_id"),
                        Status = reader.GetString("status"),
                        RegisteredAt = ReadValue(reader, "registered_at")
                    });
                }
            }

            const string attendanceSql = """
                SELECT member_id, attendance_status, time_in, time_out, remarks, marked_at
                FROM activity_attendance
                WHERE activity_id = @id
                ORDER BY member_id;
                """;
            await using (var command = new MySqlCommand(attendanceSql, connection, transaction))
            {
                command.Parameters.AddWithValue("@id", id);
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    attendance.Add(new
                    {
                        MemberId = reader.GetInt32("member_id"),
                        Status = reader.GetString("attendance_status"),
                        TimeIn = ReadValue(reader, "time_in"),
                        TimeOut = ReadValue(reader, "time_out"),
                        Remarks = ReadValue(reader, "remarks"),
                        MarkedAt = ReadValue(reader, "marked_at")
                    });
                }
            }

            await using var delete = new MySqlCommand(
                "DELETE FROM church_activities WHERE activity_id = @id;",
                connection,
                transaction);
            delete.Parameters.AddWithValue("@id", id);
            if (await delete.ExecuteNonQueryAsync() == 0)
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

        var activity = activitySnapshot
            ?? throw new InvalidOperationException("Activity snapshot was not loaded.");

        await _audit.WriteChangeAsync(
            "Activities",
            "Delete",
            $"Deleted activity '{activity.Title}'.",
            id.ToString(),
            new { Activity = activity, Participants = participants, Attendance = attendance },
            null);

        TempData["ActivityMessage"] = "Activity deleted successfully.";
        return RedirectToPage("/Activities/Index");
    }

    private async Task<bool> LoadAsync(int id)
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
                   start_datetime, end_datetime, location, organizer, status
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
            ActivityNumber = ReadValue(reader, "activity_number") as string,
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

        return true;
    }

    private static object? ReadValue(MySqlDataReader reader, string columnName)
    {
        var index = reader.GetOrdinal(columnName);
        return reader.IsDBNull(index) ? null : reader.GetValue(index);
    }

    private static async Task<ActivityRow?> LoadForDeleteAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        int id)
    {
        const string sql = """
            SELECT activity_id, activity_number, activity_type_id,
                   expected_participants, title, description,
                   start_datetime, end_datetime, location, organizer, status
            FROM church_activities
            WHERE activity_id = @id
            FOR UPDATE;
            """;

        await using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@id", id);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        return new ActivityRow
        {
            ActivityId = reader.GetInt32("activity_id"),
            ActivityNumber = ReadValue(reader, "activity_number") as string,
            ActivityTypeId = reader.IsDBNull(reader.GetOrdinal("activity_type_id"))
                ? null : reader.GetInt32("activity_type_id"),
            ExpectedParticipants = reader.IsDBNull(reader.GetOrdinal("expected_participants"))
                ? null : reader.GetInt32("expected_participants"),
            Title = reader.GetString("title"),
            Description = ReadValue(reader, "description") as string,
            StartDateTime = reader.GetDateTime("start_datetime"),
            EndDateTime = reader.IsDBNull(reader.GetOrdinal("end_datetime"))
                ? null : reader.GetDateTime("end_datetime"),
            Location = ReadValue(reader, "location") as string,
            Organizer = ReadValue(reader, "organizer") as string,
            Status = reader.GetString("status")
        };
    }
}
