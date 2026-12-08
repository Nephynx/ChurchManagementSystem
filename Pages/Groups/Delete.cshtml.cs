
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Groups;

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

    public int GroupId { get; set; }
    public string GroupName { get; set; } = "";
    public int MemberCount { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT g.group_id, g.group_name,
                   COUNT(mg.member_id) AS member_count
            FROM church_groups g
            LEFT JOIN member_groups mg ON mg.group_id = g.group_id
            WHERE g.group_id = @id
            GROUP BY g.group_id, g.group_name;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        GroupId = reader.GetInt32("group_id");
        GroupName = reader.GetString("group_name");
        MemberCount = Convert.ToInt32(reader["member_count"]);

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        if (!int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var deletedByUserId))
        {
            throw new InvalidOperationException("The signed-in user ID is missing.");
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        object? previousValue = null;
        string groupName = "";

        try
        {
            const string snapshotSql = """
                SELECT group_name, description, leader_name
                FROM church_groups
                WHERE group_id = @id
                FOR UPDATE;
                """;
            await using (var snapshot = new MySqlCommand(
                snapshotSql, connection, transaction))
            {
                snapshot.Parameters.AddWithValue("@id", id);
                await using var reader = await snapshot.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();

                groupName = reader.GetString("group_name");
                previousValue = new
                {
                    GroupId = id,
                    GroupName = groupName,
                    Description = reader.IsDBNull(reader.GetOrdinal("description"))
                        ? null : reader.GetString("description"),
                    LeaderName = reader.IsDBNull(reader.GetOrdinal("leader_name"))
                        ? null : reader.GetString("leader_name")
                };
            }

            var memberIds = new List<int>();
            const string membersSql = """
                SELECT member_id
                FROM member_groups
                WHERE group_id = @id
                ORDER BY member_id;
                """;
            await using (var members = new MySqlCommand(
                membersSql, connection, transaction))
            {
                members.Parameters.AddWithValue("@id", id);
                await using var reader = await members.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    memberIds.Add(reader.GetInt32("member_id"));
            }

            const string closeHistorySql = """
                UPDATE member_group_history
                SET removed_at = CURRENT_TIMESTAMP,
                    removed_by_user_id = @userId
                WHERE group_id = @id AND removed_at IS NULL;
                """;
            await using (var closeHistory = new MySqlCommand(
                closeHistorySql, connection, transaction))
            {
                closeHistory.Parameters.AddWithValue("@id", id);
                closeHistory.Parameters.AddWithValue("@userId", deletedByUserId);
                await closeHistory.ExecuteNonQueryAsync();
            }

            await using var delete = new MySqlCommand(
                "DELETE FROM church_groups WHERE group_id = @id;",
                connection,
                transaction);
            delete.Parameters.AddWithValue("@id", id);

            if (await delete.ExecuteNonQueryAsync() == 0)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            await transaction.CommitAsync();
            previousValue = new { Group = previousValue, MemberIds = memberIds };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        await _audit.WriteChangeAsync(
            "Groups",
            "Delete",
            $"Deleted group '{groupName}' and its member assignments.",
            id.ToString(),
            previousValue,
            null);

        TempData["SuccessMessage"] = "Group deleted successfully.";

        return RedirectToPage("/Groups/Index", new { view = "view" });
    }
}
