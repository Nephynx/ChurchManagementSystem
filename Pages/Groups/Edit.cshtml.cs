
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Groups;

public class EditModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public EditModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'DefaultConnection' was not found.");

    [BindProperty]
    public int GroupId { get; set; }

    [BindProperty]
    public string GroupName { get; set; } = "";

    [BindProperty]
    public string? Description { get; set; }

    [BindProperty]
    public string? LeaderName { get; set; }

    public List<SelectListItem> MemberOptions { get; set; } = [];

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT group_id, group_name, description, leader_name
            FROM church_groups
            WHERE group_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        GroupId = reader.GetInt32("group_id");
        GroupName = reader.GetString("group_name");
        Description = reader.IsDBNull(reader.GetOrdinal("description"))
            ? null : reader.GetString("description");
        LeaderName = reader.IsDBNull(reader.GetOrdinal("leader_name"))
            ? null : reader.GetString("leader_name");

        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            LeaderName);

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        GroupName = GroupName.Trim();
        Description = Description?.Trim();
        LeaderName = LeaderName?.Trim();
        MemberOptions = await MemberNameOptions.LoadAsync(
            _configuration,
            LeaderName);

        if (string.IsNullOrWhiteSpace(GroupName) || GroupName.Length > 100)
            ModelState.AddModelError(nameof(GroupName),
                "Enter a group name of no more than 100 characters.");

        if (Description?.Length > 255)
            ModelState.AddModelError(nameof(Description),
                "The description cannot exceed 255 characters.");

        if (LeaderName?.Length > 150)
            ModelState.AddModelError(nameof(LeaderName),
                "The leader name cannot exceed 150 characters.");

        if (!ModelState.IsValid)
            return Page();

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        object? previousValue = null;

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
                snapshot.Parameters.AddWithValue("@id", GroupId);
                await using var reader = await snapshot.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();

                previousValue = new
                {
                    GroupName = reader.GetString("group_name"),
                    Description = reader.IsDBNull(reader.GetOrdinal("description"))
                        ? null : reader.GetString("description"),
                    LeaderName = reader.IsDBNull(reader.GetOrdinal("leader_name"))
                        ? null : reader.GetString("leader_name")
                };
            }

            const string updateSql = """
                UPDATE church_groups
                SET group_name = @name,
                    description = @description,
                    leader_name = @leader
                WHERE group_id = @id;
                """;
            await using var update = new MySqlCommand(
                updateSql, connection, transaction);
            update.Parameters.AddWithValue("@name", GroupName);
            update.Parameters.AddWithValue("@description",
                string.IsNullOrWhiteSpace(Description)
                    ? DBNull.Value : Description);
            update.Parameters.AddWithValue("@leader",
                string.IsNullOrWhiteSpace(LeaderName)
                    ? DBNull.Value : LeaderName);
            update.Parameters.AddWithValue("@id", GroupId);
            await update.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(nameof(GroupName),
                "Another group already uses this name.");
            return Page();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        await _audit.WriteChangeAsync(
            "Groups",
            "Update",
            $"Updated group '{GroupName}'.",
            GroupId.ToString(),
            previousValue,
            new
            {
                GroupName,
                Description,
                LeaderName
            });

        TempData["SuccessMessage"] = "Group updated successfully.";
        return RedirectToPage("/Groups/Index", new
        {
            view = "view"
        });
    }
}
