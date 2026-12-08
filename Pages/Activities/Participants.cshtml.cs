using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Activities;

public class ParticipantOption
{
    public int MemberId { get; set; }
    public string MembershipNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public bool IsRegistered { get; set; }
}

public class ParticipantsModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public ParticipantsModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    public int ActivityId { get; set; }
    public string ActivityTitle { get; set; } = "";
    public string ActivityStatus { get; set; } = "";
    public List<ParticipantOption> Members { get; set; } = [];

    [BindProperty]
    public List<int> SelectedMemberIds { get; set; } = [];

    public async Task<IActionResult> OnGetAsync(int id)
    {
        if (!await LoadAsync(id))
            return NotFound();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var previousParticipants = new List<object>();

        try
        {
            string? status;
            await using (var check = new MySqlCommand(
                "SELECT title, status FROM church_activities WHERE activity_id=@id FOR UPDATE;",
                connection, transaction))
            {
                check.Parameters.AddWithValue("@id", id);
                await using var reader = await check.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();
                ActivityTitle = reader.GetString("title");
                status = reader.GetString("status");
            }
            if (status == "Cancelled")
            {
                await transaction.RollbackAsync();
                TempData["ParticipantMessage"] = "Cancelled activities cannot accept participants.";
                return RedirectToPage(new { id });
            }

            var validIds = new HashSet<int>();
            await using (var command = new MySqlCommand(
                "SELECT member_id FROM members WHERE membership_status='Active';", connection, transaction))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                    validIds.Add(reader.GetInt32("member_id"));
            }
            SelectedMemberIds = SelectedMemberIds.Distinct().ToList();
            if (SelectedMemberIds.Any(memberId => !validIds.Contains(memberId)))
            {
                await transaction.RollbackAsync();
                TempData["ParticipantMessage"] = "One or more selected members are not active.";
                return RedirectToPage(new { id });
            }

            await using (var read = new MySqlCommand(
                "SELECT member_id, status FROM activity_participants WHERE activity_id=@id ORDER BY member_id;",
                connection, transaction))
            {
                read.Parameters.AddWithValue("@id", id);
                await using var reader = await read.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    previousParticipants.Add(new
                    {
                        MemberId = reader.GetInt32("member_id"),
                        Status = reader.GetString("status")
                    });
                }
            }

            await using (var cancel = new MySqlCommand(
                "UPDATE activity_participants SET status='Cancelled' WHERE activity_id=@id;", connection, transaction))
            {
                cancel.Parameters.AddWithValue("@id", id);
                await cancel.ExecuteNonQueryAsync();
            }

            const string upsertSql = """
                INSERT INTO activity_participants (activity_id, member_id, status)
                VALUES (@activityId, @memberId, 'Registered')
                ON DUPLICATE KEY UPDATE status='Registered';
                """;
            await using (var upsert = new MySqlCommand(upsertSql, connection, transaction))
            {
                upsert.Parameters.Add("@activityId", MySqlDbType.Int32).Value = id;
                var memberParameter = upsert.Parameters.Add("@memberId", MySqlDbType.Int32);
                foreach (var memberId in SelectedMemberIds)
                {
                    memberParameter.Value = memberId;
                    await upsert.ExecuteNonQueryAsync();
                }
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        await _audit.WriteChangeAsync(
            "Activity Participants",
            "Update",
            $"Updated registered members for activity '{ActivityTitle}'.",
            id.ToString(),
            previousParticipants,
            SelectedMemberIds.Select(memberId => new
            {
                MemberId = memberId,
                Status = "Registered"
            }).ToList());

        TempData["ParticipantMessage"] = "Activity participants saved.";
        return RedirectToPage(new { id });
    }

    private async Task<bool> LoadAsync(int id)
    {
        ActivityId = id;
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string activitySql = "SELECT title, status FROM church_activities WHERE activity_id=@id;";
        await using (var command = new MySqlCommand(activitySql, connection))
        {
            command.Parameters.AddWithValue("@id", id);
            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return false;
            ActivityTitle = reader.GetString("title");
            ActivityStatus = reader.GetString("status");
        }

        const string membersSql = """
            SELECT m.member_id, m.membership_number,
                   CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) AS full_name,
                   COALESCE(p.status='Registered', 0) AS is_registered
            FROM members m
            LEFT JOIN activity_participants p
                ON p.member_id=m.member_id AND p.activity_id=@id
            WHERE m.membership_status='Active' OR p.status='Registered'
            ORDER BY m.last_name, m.first_name;
            """;
        await using var membersCommand = new MySqlCommand(membersSql, connection);
        membersCommand.Parameters.AddWithValue("@id", id);
        await using var membersReader = await membersCommand.ExecuteReaderAsync();
        while (await membersReader.ReadAsync())
        {
            var member = new ParticipantOption
            {
                MemberId = membersReader.GetInt32("member_id"),
                MembershipNumber = membersReader.GetString("membership_number"),
                FullName = membersReader.GetString("full_name"),
                IsRegistered = membersReader.GetBoolean("is_registered")
            };
            Members.Add(member);
            if (member.IsRegistered)
                SelectedMemberIds.Add(member.MemberId);
        }
        return true;
    }
}