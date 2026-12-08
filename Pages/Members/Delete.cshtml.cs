
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Members;

public class DeleteModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public DeleteModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'DefaultConnection' was not found.");

    public MemberRow? Member { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT member_id, membership_number, first_name, middle_name,
                   last_name, contact_number, email, address, date_joined,
                   membership_status
            FROM members
            WHERE member_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        Member = new MemberRow
        {
            MemberId = reader.GetInt32("member_id"),
            MembershipNumber = reader.GetString("membership_number"),
            FirstName = reader.GetString("first_name"),
            MiddleName = reader.IsDBNull(reader.GetOrdinal("middle_name"))
                ? null : reader.GetString("middle_name"),
            LastName = reader.GetString("last_name"),
            ContactNumber = reader.IsDBNull(reader.GetOrdinal("contact_number"))
                ? null : reader.GetString("contact_number"),
            Email = reader.IsDBNull(reader.GetOrdinal("email"))
                ? null : reader.GetString("email"),
            Address = reader.IsDBNull(reader.GetOrdinal("address"))
                ? null : reader.GetString("address"),
            DateJoined = reader.GetDateTime("date_joined"),
            MembershipStatus = reader.GetString("membership_status")
        };

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        object? previousValue = null;
        object? afterValue = null;
        string membershipNumber = "";

        try
        {
            const string memberSql = """
                SELECT member_id, membership_number, member_type_id,
                       first_name, middle_name, last_name, contact_number,
                       email, address, date_of_birth, sex,
                       emergency_contact_name, emergency_contact_number,
                       remarks, date_joined, membership_status, created_at
                FROM members
                WHERE member_id = @id
                FOR UPDATE;
                """;
            var memberSnapshot = await ReadRowsAsync(
                connection, transaction, memberSql, id);

            if (memberSnapshot.Count == 0)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            var userAccounts = await ReadRowsAsync(connection, transaction, """
                SELECT user_id, username, full_name, role, member_id,
                       is_active, created_at
                FROM users
                WHERE member_id = @id;
                """, id);

            var relatedRecords = new
            {
                UserAccounts = userAccounts,
                Groups = await ReadRowsAsync(connection, transaction, """
                    SELECT group_id, joined_at
                    FROM member_groups
                    WHERE member_id = @id;
                    """, id),
                Categories = await ReadRowsAsync(connection, transaction, """
                    SELECT category_id, assigned_at
                    FROM member_category_assignments
                    WHERE member_id = @id;
                    """, id),
                ActivityRegistrations = await ReadRowsAsync(connection, transaction, """
                    SELECT activity_id, status, registered_at
                    FROM activity_participants
                    WHERE member_id = @id;
                    """, id),
                ActivityAttendance = await ReadRowsAsync(connection, transaction, """
                    SELECT activity_id, attendance_status, time_in, time_out,
                           remarks, recorded_by, marked_at
                    FROM activity_attendance
                    WHERE member_id = @id;
                    """, id),
                EventRegistrations = await ReadRowsAsync(connection, transaction, """
                    SELECT event_id, attendance_status, registered_at
                    FROM event_participants
                    WHERE member_id = @id;
                    """, id)
            };

            await using var delete = new MySqlCommand(
                "DELETE FROM members WHERE member_id = @id;",
                connection,
                transaction);
            delete.Parameters.AddWithValue("@id", id);

            if (await delete.ExecuteNonQueryAsync() == 0)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            await transaction.CommitAsync();

            membershipNumber = Convert.ToString(
                memberSnapshot[0]["membership_number"]) ?? "";
            var unlinkedAccounts = userAccounts.Select(account => new
            {
                UserId = account["user_id"],
                Username = account["username"],
                FullName = account["full_name"],
                Role = account["role"],
                MemberId = (int?)null
            });
            previousValue = new
            {
                Member = memberSnapshot[0],
                RelatedRecords = relatedRecords
            };
            afterValue = new
            {
                Member = (object?)null,
                UserAccounts = unlinkedAccounts
            };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        await _audit.WriteChangeAsync(
            "Members",
            "Delete",
            $"Deleted member '{membershipNumber}'.",
            id.ToString(),
            previousValue,
            afterValue);

        TempData["SuccessMessage"] = "Member deleted successfully.";

        return RedirectToPage("/Members/Index");
    }

    private static async Task<List<Dictionary<string, object?>>> ReadRowsAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        string sql,
        int memberId)
    {
        var rows = new List<Dictionary<string, object?>>();
        await using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@id", memberId);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>();
            for (var index = 0; index < reader.FieldCount; index++)
            {
                row[reader.GetName(index)] = reader.IsDBNull(index)
                    ? null
                    : reader.GetValue(index);
            }

            rows.Add(row);
        }

        return rows;
    }
}
