using System.Security.Claims;
using MySqlConnector;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using ChurchOrganizationSystem.Services;
using System.Text.Json;

namespace ChurchOrganizationSystem.Pages.Members;

public class AssignmentsModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public AssignmentsModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Database connection string is missing.");

    public int MemberId { get; set; }
    public string MemberName { get; set; } = "";

    public List<OptionRow> Categories { get; set; } = new();
    public List<OptionRow> Groups { get; set; } = new();

    [BindProperty]
    public List<int> SelectedCategoryIds { get; set; } = new();

    [BindProperty]
    public List<int> SelectedGroupIds { get; set; } = new();

    public string? Message { get; set; }
    public bool SaveSucceeded { get; set; }

    public class OptionRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        MemberId = id;

        await using var connection =
            new MySqlConnection(ConnectionString);

        await connection.OpenAsync();

        const string memberSql = @"
            SELECT first_name, last_name
            FROM members
            WHERE member_id = @id;";

        await using (var command = new MySqlCommand(memberSql, connection))
        {
            command.Parameters.AddWithValue("@id", id);

            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return NotFound();

            MemberName =
                reader.GetString("first_name") + " " +
                reader.GetString("last_name");
        }

        await LoadOptionsAsync(connection);
        await LoadAssignmentsAsync(connection);

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        MemberId = id;

        await using var connection =
            new MySqlConnection(ConnectionString);

        await connection.OpenAsync();

        await using (var command = new MySqlCommand(
            "SELECT COUNT(*) FROM members WHERE member_id = @id;",
            connection))
        {
            command.Parameters.AddWithValue("@id", id);

            if (Convert.ToInt32(await command.ExecuteScalarAsync()) == 0)
                return NotFound();
        }

        var validCategoryIds = await GetValidIdsAsync(
            connection, "member_categories", "category_id",
            SelectedCategoryIds);

        var validGroupIds = await GetValidIdsAsync(
            connection, "church_groups", "group_id",
            SelectedGroupIds);

        if (validCategoryIds.Count != SelectedCategoryIds.Distinct().Count()
            || validGroupIds.Count != SelectedGroupIds.Distinct().Count())
        {
            Message = "One or more selected categories or groups are invalid.";
            await ReloadPageAsync(connection);
            return Page();
        }

        if (!int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var changedByUserId))
        {
            throw new InvalidOperationException("The signed-in user ID is missing.");
        }

        List<int> previousCategoryIds;
        List<int> previousGroupIds;

        await using var transaction =
            await connection.BeginTransactionAsync();

        try
        {
            await using (var memberLock = new MySqlCommand(
                "SELECT member_id FROM members WHERE member_id = @id FOR UPDATE;",
                connection, transaction))
            {
                memberLock.Parameters.AddWithValue("@id", id);
                if (await memberLock.ExecuteScalarAsync() is null)
                    return NotFound();
            }

            previousCategoryIds = await ReadAssignmentIdsAsync(
                connection, transaction, "member_category_assignments", "category_id", id);
            previousGroupIds = await ReadAssignmentIdsAsync(
                connection, transaction, "member_groups", "group_id", id);

            await using (var command = new MySqlCommand(
                "DELETE FROM member_category_assignments WHERE member_id = @id;",
                connection, transaction))
            {
                command.Parameters.AddWithValue("@id", id);
                await command.ExecuteNonQueryAsync();
            }

            foreach (var categoryId in validCategoryIds)
            {
                await using var command = new MySqlCommand(@"
                    INSERT INTO member_category_assignments
                        (member_id, category_id)
                    VALUES (@memberId, @optionId);",
                    connection, transaction);

                command.Parameters.AddWithValue("@memberId", id);
                command.Parameters.AddWithValue("@optionId", categoryId);
                await command.ExecuteNonQueryAsync();
            }

            foreach (var groupId in previousGroupIds.Except(validGroupIds))
            {
                await using (var delete = new MySqlCommand("""
                    DELETE FROM member_groups
                    WHERE member_id = @memberId AND group_id = @groupId;
                    """, connection, transaction))
                {
                    delete.Parameters.AddWithValue("@memberId", id);
                    delete.Parameters.AddWithValue("@groupId", groupId);
                    await delete.ExecuteNonQueryAsync();
                }

                await using var history = new MySqlCommand("""
                    UPDATE member_group_history
                    SET removed_at = CURRENT_TIMESTAMP,
                        removed_by_user_id = @userId
                    WHERE member_id = @memberId
                      AND group_id = @groupId
                      AND removed_at IS NULL;
                    """, connection, transaction);
                history.Parameters.AddWithValue("@memberId", id);
                history.Parameters.AddWithValue("@groupId", groupId);
                history.Parameters.AddWithValue("@userId", changedByUserId);
                await history.ExecuteNonQueryAsync();
            }

            foreach (var groupId in validGroupIds.Except(previousGroupIds))
            {
                await using (var assignment = new MySqlCommand("""
                    INSERT INTO member_groups (member_id, group_id)
                    VALUES (@memberId, @groupId);
                    """, connection, transaction))
                {
                    assignment.Parameters.AddWithValue("@memberId", id);
                    assignment.Parameters.AddWithValue("@groupId", groupId);
                    await assignment.ExecuteNonQueryAsync();
                }

                await using var history = new MySqlCommand("""
                    INSERT INTO member_group_history
                        (member_id, group_id, group_name, assigned_by_user_id)
                    SELECT @memberId, group_id, group_name, @userId
                    FROM church_groups
                    WHERE group_id = @groupId;
                    """, connection, transaction);
                history.Parameters.AddWithValue("@memberId", id);
                history.Parameters.AddWithValue("@groupId", groupId);
                history.Parameters.AddWithValue("@userId", changedByUserId);
                await history.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }
        catch (MySqlException)
        {
            if (transaction.Connection is not null)
                await transaction.RollbackAsync();
            Message = "Unable to save assignments. Please try again.";
            await ReloadPageAsync(connection);
            return Page();
        }

        await _audit.WriteAsync(
            "Member Assignments",
            "Update",
            $"Updated group and category assignments for member ID {id}.",
            id.ToString(),
            JsonSerializer.Serialize(new { Categories = previousCategoryIds, Groups = previousGroupIds }),
            JsonSerializer.Serialize(new { Categories = validCategoryIds, Groups = validGroupIds }));

        TempData["AssignmentMessage"] =
            "Member categories and groups saved successfully.";

        return RedirectToPage(new { id });
    }

    private static async Task<List<int>> ReadAssignmentIdsAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        string table,
        string idColumn,
        int memberId)
    {
        var ids = new List<int>();
        var sql = $"SELECT {idColumn} FROM {table} WHERE member_id = @memberId;";
        await using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@memberId", memberId);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            ids.Add(reader.GetInt32(0));
        return ids;
    }

    private async Task<List<int>> GetValidIdsAsync(
        MySqlConnection connection,
        string table,
        string idColumn,
        List<int> requestedIds)
    {
        var validIds = new List<int>();

        foreach (var requestedId in requestedIds.Distinct())
        {
            var sql = $"SELECT COUNT(*) FROM {table} WHERE {idColumn} = @id;";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@id", requestedId);

            if (Convert.ToInt32(await command.ExecuteScalarAsync()) > 0)
                validIds.Add(requestedId);
        }

        return validIds;
    }

    private async Task LoadOptionsAsync(MySqlConnection connection)
    {
        Categories.Clear();
        Groups.Clear();

        const string categorySql = @"
            SELECT category_id, category_name
            FROM member_categories ORDER BY category_name;";

        await using (var command =
            new MySqlCommand(categorySql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                Categories.Add(new OptionRow
                {
                    Id = reader.GetInt32("category_id"),
                    Name = reader.GetString("category_name")
                });
            }
        }

        const string groupSql = @"
            SELECT group_id, group_name
            FROM church_groups ORDER BY group_name;";

        await using (var command =
            new MySqlCommand(groupSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                Groups.Add(new OptionRow
                {
                    Id = reader.GetInt32("group_id"),
                    Name = reader.GetString("group_name")
                });
            }
        }
    }

    private async Task LoadAssignmentsAsync(MySqlConnection connection)
    {
        SelectedCategoryIds.Clear();
        SelectedGroupIds.Clear();

        const string categorySql = @"
            SELECT category_id
            FROM member_category_assignments
            WHERE member_id = @id;";

        await using (var command =
            new MySqlCommand(categorySql, connection))
        {
            command.Parameters.AddWithValue("@id", MemberId);
            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
                SelectedCategoryIds.Add(reader.GetInt32("category_id"));
        }

        const string groupSql = @"
            SELECT group_id
            FROM member_groups
            WHERE member_id = @id;";

        await using (var command =
            new MySqlCommand(groupSql, connection))
        {
            command.Parameters.AddWithValue("@id", MemberId);
            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
                SelectedGroupIds.Add(reader.GetInt32("group_id"));
        }
    }

    private async Task ReloadPageAsync(MySqlConnection connection)
    {
        await using var command = new MySqlCommand(@"
            SELECT first_name, last_name
            FROM members WHERE member_id = @id;", connection);

        command.Parameters.AddWithValue("@id", MemberId);

        await using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            MemberName =
                reader.GetString("first_name") + " " +
                reader.GetString("last_name");
        }

        await reader.DisposeAsync();

        await LoadOptionsAsync(connection);
    }
}
