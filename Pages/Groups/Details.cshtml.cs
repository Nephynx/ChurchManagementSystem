using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Groups;

public class DetailsModel : PageModel
{
    private readonly IConfiguration _configuration;

    public DetailsModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public int GroupId { get; set; }
    public string GroupName { get; set; } = "";
    public string? Description { get; set; }
    public string? LeaderName { get; set; }
    public List<MemberRow> Members { get; set; } = [];

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'DefaultConnection' was not found.");

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string groupSql = """
            SELECT group_id, group_name, description, leader_name
            FROM church_groups
            WHERE group_id = @id;
            """;

        await using (var command = new MySqlCommand(groupSql, connection))
        {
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
        }

        const string membersSql = """
            SELECT m.membership_number, m.first_name, m.last_name,
                   m.contact_number
            FROM member_groups AS mg
            INNER JOIN members AS m ON m.member_id = mg.member_id
            WHERE mg.group_id = @id
            ORDER BY m.last_name, m.first_name;
            """;

        await using var membersCommand = new MySqlCommand(membersSql, connection);
        membersCommand.Parameters.AddWithValue("@id", id);
        await using var membersReader = await membersCommand.ExecuteReaderAsync();

        while (await membersReader.ReadAsync())
        {
            Members.Add(new MemberRow
            {
                MembershipNumber = membersReader.GetString("membership_number"),
                FullName =
                    $"{membersReader.GetString("first_name")} {membersReader.GetString("last_name")}",
                ContactNumber = membersReader.IsDBNull(
                    membersReader.GetOrdinal("contact_number"))
                    ? null : membersReader.GetString("contact_number")
            });
        }

        return Page();
    }

    public class MemberRow
    {
        public string MembershipNumber { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? ContactNumber { get; set; }
    }
}
