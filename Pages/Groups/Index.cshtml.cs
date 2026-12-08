using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Groups;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public IndexModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    public class GroupRow
    {
        public int GroupId { get; set; }
        public string GroupName { get; set; } = "";
        public string? Description { get; set; }
        public string? LeaderName { get; set; }
    }

    public class MemberChoice
    {
        public int MemberId { get; set; }
        public string MembershipNumber { get; set; } = "";
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        public string? ContactNumber { get; set; }
        public bool IsAssigned { get; set; }
    }

    public List<GroupRow> Groups { get; set; } = [];
    public List<MemberChoice> Members { get; set; } = [];
    public List<SelectListItem> MemberNames { get; set; } = [];
    public int? SelectedGroupId { get; set; }
    public GroupRow? SelectedGroup =>
        Groups.FirstOrDefault(group => group.GroupId == SelectedGroupId);
    public int AssignedCount => Members.Count(member => member.IsAssigned);

    [BindProperty(Name = "view", SupportsGet = true)]
    public string ViewMode { get; set; } = "view";

    [BindProperty]
    public List<int>? SelectedMemberIds { get; set; }

    [BindProperty]
    public string NewGroupName { get; set; } = "";

    [BindProperty]
    public string? NewGroupDescription { get; set; }

    [BindProperty]
    public string? NewLeaderName { get; set; }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'DefaultConnection' was not found.");

    public async Task OnGetAsync(int? groupId)
    {
        if (ViewMode is not ("view" or "manage" or "add"))
            ViewMode = "view";

        await LoadPageDataAsync(groupId);
    }

    private async Task LoadPageDataAsync(int? groupId)
    {
        Groups = [];
        Members = [];
        MemberNames = await MemberNameOptions.LoadAsync(
            _configuration,
            NewLeaderName);

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string groupsSql = """
            SELECT group_id, group_name, description, leader_name
            FROM church_groups
            ORDER BY group_name;
            """;

        await using (var command = new MySqlCommand(groupsSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                Groups.Add(new GroupRow
                {
                    GroupId = reader.GetInt32("group_id"),
                    GroupName = reader.GetString("group_name"),
                    Description = reader.IsDBNull(reader.GetOrdinal("description"))
                        ? null : reader.GetString("description"),
                    LeaderName = reader.IsDBNull(reader.GetOrdinal("leader_name"))
                        ? null : reader.GetString("leader_name")
                });
            }
        }

        if (Groups.Count == 0)
        {
            SelectedGroupId = null;
            return;
        }

        SelectedGroupId = groupId.HasValue &&
                          Groups.Any(group => group.GroupId == groupId.Value)
            ? groupId.Value
            : Groups[0].GroupId;

        if (ViewMode is not ("view" or "manage"))
            return;

        const string membersSql = """
            SELECT
                m.member_id,
                m.membership_number,
                m.first_name,
                m.last_name,
                m.contact_number,
                CASE WHEN mg.member_id IS NULL THEN 0 ELSE 1 END AS is_assigned
            FROM members AS m
            LEFT JOIN member_groups AS mg
                ON mg.member_id = m.member_id
                AND mg.group_id = @groupId
            ORDER BY m.last_name, m.first_name;
            """;

        await using var memberCommand = new MySqlCommand(membersSql, connection);
        memberCommand.Parameters.AddWithValue("@groupId", SelectedGroupId.Value);
        await using var memberReader = await memberCommand.ExecuteReaderAsync();

        while (await memberReader.ReadAsync())
        {
            Members.Add(new MemberChoice
            {
                MemberId = memberReader.GetInt32("member_id"),
                MembershipNumber = memberReader.GetString("membership_number"),
                FirstName = memberReader.GetString("first_name"),
                LastName = memberReader.GetString("last_name"),
                ContactNumber = memberReader.IsDBNull(
                    memberReader.GetOrdinal("contact_number"))
                    ? null : memberReader.GetString("contact_number"),
                IsAssigned = memberReader.GetInt32("is_assigned") == 1
            });
        }
    }

    public async Task<IActionResult> OnPostCreateGroupAsync()
    {
        NewGroupName = NewGroupName.Trim();
        NewGroupDescription = NewGroupDescription?.Trim();
        NewLeaderName = NewLeaderName?.Trim();

        if (string.IsNullOrWhiteSpace(NewGroupName) ||
            NewGroupName.Length > 100)
        {
            ModelState.AddModelError(
                nameof(NewGroupName),
                "Enter a group name of no more than 100 characters.");
        }

        if (NewGroupDescription?.Length > 255)
        {
            ModelState.AddModelError(
                nameof(NewGroupDescription),
                "The description cannot exceed 255 characters.");
        }

        if (NewLeaderName?.Length > 150)
        {
            ModelState.AddModelError(
                nameof(NewLeaderName),
                "The leader name cannot exceed 150 characters.");
        }

        if (!ModelState.IsValid)
        {
            await LoadPageDataAsync(null);
            return Page();
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            INSERT INTO church_groups (group_name, description, leader_name)
            VALUES (@name, @description, @leader);
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", NewGroupName);
        command.Parameters.AddWithValue("@description",
            string.IsNullOrWhiteSpace(NewGroupDescription)
                ? DBNull.Value : NewGroupDescription);
        command.Parameters.AddWithValue("@leader",
            string.IsNullOrWhiteSpace(NewLeaderName)
                ? DBNull.Value : NewLeaderName);

        int newGroupId;
        try
        {
            await command.ExecuteNonQueryAsync();
            newGroupId = checked((int)command.LastInsertedId);
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            ModelState.AddModelError(
                nameof(NewGroupName),
                "A group with this name already exists.");

            await LoadPageDataAsync(null);
            return Page();
        }

        await _audit.WriteChangeAsync(
            "Groups",
            "Create",
            $"Created group '{NewGroupName}'.",
            newGroupId.ToString(),
            null,
            new
            {
                GroupName = NewGroupName,
                Description = NewGroupDescription,
                LeaderName = NewLeaderName
            });

        TempData["SuccessMessage"] = "Group created successfully.";
        return RedirectToPage("/Groups/Index", new { view = "add" });
    }

    public async Task<IActionResult> OnPostSaveAssignmentsAsync(int groupId)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var previousMemberIds = new List<int>();
        var currentMemberIds = new List<int>();

        try
        {
            const string checkSql =
                "SELECT group_id FROM church_groups WHERE group_id = @groupId FOR UPDATE;";

            await using (var checkCommand = new MySqlCommand(
                checkSql, connection, transaction))
            {
                checkCommand.Parameters.AddWithValue("@groupId", groupId);
                var existingGroupId = await checkCommand.ExecuteScalarAsync();

                if (existingGroupId is null)
                {
                    await transaction.RollbackAsync();
                    return NotFound();
                }
            }

            previousMemberIds = await ReadMemberIdsAsync(
                connection, transaction, groupId);

            const string deleteSql =
                "DELETE FROM member_groups WHERE group_id = @groupId;";

            await using (var deleteCommand = new MySqlCommand(
                deleteSql, connection, transaction))
            {
                deleteCommand.Parameters.AddWithValue("@groupId", groupId);
                await deleteCommand.ExecuteNonQueryAsync();
            }

            const string insertSql = """
                INSERT INTO member_groups (member_id, group_id)
                SELECT member_id, @groupId
                FROM members
                WHERE member_id = @memberId;
                """;

            foreach (int memberId in (SelectedMemberIds ?? []).Distinct())
            {
                await using var insertCommand = new MySqlCommand(
                    insertSql, connection, transaction);
                insertCommand.Parameters.AddWithValue("@groupId", groupId);
                insertCommand.Parameters.AddWithValue("@memberId", memberId);
                await insertCommand.ExecuteNonQueryAsync();
            }

            currentMemberIds = await ReadMemberIdsAsync(
                connection, transaction, groupId);
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        await _audit.WriteChangeAsync(
            "Group Assignments",
            "Update",
            $"Updated member assignments for group ID {groupId}.",
            groupId.ToString(),
            previousMemberIds,
            currentMemberIds);

        TempData["SuccessMessage"] = "Group membership saved successfully.";
        return RedirectToPage("/Groups/Index", new
        {
            view = "manage",
            groupId
        });
    }

    private static async Task<List<int>> ReadMemberIdsAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        int groupId)
    {
        var memberIds = new List<int>();
        const string sql = """
            SELECT member_id
            FROM member_groups
            WHERE group_id = @groupId
            ORDER BY member_id;
            """;

        await using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@groupId", groupId);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            memberIds.Add(reader.GetInt32("member_id"));

        return memberIds;
    }
}
