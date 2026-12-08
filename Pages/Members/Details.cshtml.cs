using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Members;

public class ActivityHistoryRow
{
    public string Title { get; set; } = "";
    public DateTime StartDateTime { get; set; }
    public string? Location { get; set; }
    public string AttendanceStatus { get; set; } = "";
}

public class ActivityParticipationRow
{
    public string Title { get; set; } = "";
    public DateTime StartDateTime { get; set; }
    public string? Location { get; set; }
    public string Status { get; set; } = "";
}

public class ContributionHistoryRow
{
    public int ContributionId { get; set; }
    public string ReceiptNumber { get; set; } = "";
    public string TypeName { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTime ContributionDate { get; set; }
    public string PaymentMethod { get; set; } = "";
}

public class EventHistoryRow
{
    public string Title { get; set; } = "";
    public DateTime StartDateTime { get; set; }
    public string? Location { get; set; }
    public string AttendanceStatus { get; set; } = "";
}

public class GroupAssignmentHistoryRow
{
    public string GroupName { get; set; } = "";
    public DateTime AssignedAt { get; set; }
    public DateTime? RemovedAt { get; set; }
    public string? AssignedBy { get; set; }
    public string? RemovedBy { get; set; }
}

public class DetailsModel : PageModel
{
    private readonly IConfiguration _configuration;

    public DetailsModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public MemberRow? Member { get; set; }

    public List<string> AssignedCategories { get; set; } = new();

    public List<string> AssignedGroups { get; set; } = new();

    public List<ActivityHistoryRow> ActivityHistory { get; set; } = [];
    public List<ActivityParticipationRow> ActivityParticipation { get; set; } = [];
    public List<GroupAssignmentHistoryRow> GroupAssignmentHistory { get; set; } = [];

    public List<ContributionHistoryRow> ContributionHistory { get; set; } = [];
    public List<EventHistoryRow> EventHistory { get; set; } = [];

    public decimal TotalContributions =>
        ContributionHistory.Sum(c => c.Amount);

    public int ActivitiesAttended =>
        ActivityHistory.Count(row => row.AttendanceStatus is "Present" or "Late");

    public int AttendanceCounted =>
        ActivityHistory.Count(row => row.AttendanceStatus is "Present" or "Absent" or "Late");

    public int ActivitiesPresent =>
        ActivityHistory.Count(row => row.AttendanceStatus == "Present");

    public double AttendanceRate =>
        AttendanceCounted == 0 ? 0 : Math.Round(ActivitiesPresent * 100.0 / AttendanceCounted, 1);

    public int EventsJoined =>
        EventHistory.Count(row => row.AttendanceStatus != "Cancelled");

    public async Task<IActionResult> OnGetAsync(int id)
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        const string memberSql = """
                 SELECT member_id, membership_number, member_type_id,
                   first_name, middle_name, last_name,
                   contact_number, email, address,
                     date_of_birth, sex, emergency_contact_name,
                     emergency_contact_number, remarks,
                   date_joined, membership_status
            FROM members
            WHERE member_id = @id;
            """;

        await using (var command =
            new MySqlCommand(memberSql, connection))
        {
            command.Parameters.AddWithValue("@id", id);

            await using var reader =
                await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                return NotFound();
            }

            Member = new MemberRow
            {
                MemberId = reader.GetInt32("member_id"),
                MembershipNumber =
                    reader.GetString("membership_number"),
                MemberTypeId = reader.IsDBNull(reader.GetOrdinal("member_type_id")) ? null : reader.GetInt32("member_type_id"),
                FirstName = reader.GetString("first_name"),
                MiddleName = reader["middle_name"] as string,
                LastName = reader.GetString("last_name"),
                ContactNumber = reader["contact_number"] as string,
                Email = reader["email"] as string,
                Address = reader["address"] as string,
                DateOfBirth = reader.IsDBNull(reader.GetOrdinal("date_of_birth")) ? null : reader.GetDateTime("date_of_birth"),
                Sex = reader["sex"] as string,
                EmergencyContactName = reader["emergency_contact_name"] as string,
                EmergencyContactNumber = reader["emergency_contact_number"] as string,
                Remarks = reader["remarks"] as string,
                DateJoined = reader.GetDateTime("date_joined"),
                MembershipStatus =
                    reader.GetString("membership_status")
            };
        }

        await LoadActivityParticipationAsync(connection, id);
        await LoadActivityHistoryAsync(connection, id);
        await LoadContributionHistoryAsync(connection, id);
        await LoadEventHistoryAsync(connection, id);

        const string memberTypeSql = "SELECT type_name FROM member_types WHERE member_type_id=@typeId;";
        if (Member.MemberTypeId.HasValue)
        {
            await using var typeCommand = new MySqlCommand(memberTypeSql, connection);
            typeCommand.Parameters.AddWithValue("@typeId", Member.MemberTypeId.Value);
            Member.MemberTypeName = Convert.ToString(await typeCommand.ExecuteScalarAsync());
        }

        const string categorySql = """
            SELECT c.category_name
            FROM member_category_assignments AS a
            JOIN member_categories AS c
                ON a.category_id = c.category_id
            WHERE a.member_id = @id
            ORDER BY c.category_name;
            """;

        await using (var command =
            new MySqlCommand(categorySql, connection))
        {
            command.Parameters.AddWithValue("@id", id);

            await using var reader =
                await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                AssignedCategories.Add(
                    reader.GetString("category_name"));
            }
        }

        const string groupSql = """
            SELECT g.group_name
            FROM member_groups AS mg
            JOIN church_groups AS g
                ON mg.group_id = g.group_id
            WHERE mg.member_id = @id
            ORDER BY g.group_name;
            """;

        await using (var command =
            new MySqlCommand(groupSql, connection))
        {
            command.Parameters.AddWithValue("@id", id);

            await using var reader =
                await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                AssignedGroups.Add(
                    reader.GetString("group_name"));
            }
        }

        await LoadGroupAssignmentHistoryAsync(connection, id);

        return Page();
    }

    private async Task LoadGroupAssignmentHistoryAsync(
        MySqlConnection connection,
        int memberId)
    {
        const string sql = """
            SELECT assignment_history.group_name,
                   assignment_history.assigned_at,
                   assignment_history.removed_at,
                   assigned_by.full_name AS assigned_by,
                   removed_by.full_name AS removed_by
            FROM member_group_history AS assignment_history
            LEFT JOIN users AS assigned_by
                ON assigned_by.user_id = assignment_history.assigned_by_user_id
            LEFT JOIN users AS removed_by
                ON removed_by.user_id = assignment_history.removed_by_user_id
            WHERE assignment_history.member_id = @memberId
            ORDER BY assignment_history.assigned_at DESC,
                     assignment_history.history_id DESC;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@memberId", memberId);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            GroupAssignmentHistory.Add(new GroupAssignmentHistoryRow
            {
                GroupName = reader.GetString("group_name"),
                AssignedAt = reader.GetDateTime("assigned_at"),
                RemovedAt = reader.IsDBNull(reader.GetOrdinal("removed_at"))
                    ? null
                    : reader.GetDateTime("removed_at"),
                AssignedBy = reader.IsDBNull(reader.GetOrdinal("assigned_by"))
                    ? null
                    : reader.GetString("assigned_by"),
                RemovedBy = reader.IsDBNull(reader.GetOrdinal("removed_by"))
                    ? null
                    : reader.GetString("removed_by")
            });
        }
    }

    private async Task LoadActivityParticipationAsync(MySqlConnection connection, int memberId)
    {
        const string sql = """
            SELECT a.title, a.start_datetime, a.location, p.status
            FROM activity_participants p
            INNER JOIN church_activities a ON a.activity_id = p.activity_id
            WHERE p.member_id = @memberId
            ORDER BY a.start_datetime DESC;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@memberId", memberId);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ActivityParticipation.Add(new ActivityParticipationRow
            {
                Title = reader.GetString("title"),
                StartDateTime = reader.GetDateTime("start_datetime"),
                Location = reader.IsDBNull(reader.GetOrdinal("location"))
                    ? null : reader.GetString("location"),
                Status = reader.GetString("status")
            });
        }
    }

    private async Task LoadActivityHistoryAsync(MySqlConnection connection, int memberId)
    {
        ActivityHistory = [];

        const string sql = """
            SELECT a.title, a.start_datetime, a.location,
                   aa.attendance_status
            FROM activity_attendance aa
            INNER JOIN church_activities a
                ON a.activity_id = aa.activity_id
            WHERE aa.member_id = @memberId
            ORDER BY a.start_datetime DESC;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@memberId", memberId);

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            ActivityHistory.Add(new ActivityHistoryRow
            {
                Title = reader.GetString("title"),
                StartDateTime = reader.GetDateTime("start_datetime"),
                Location = reader.IsDBNull(reader.GetOrdinal("location"))
                    ? null
                    : reader.GetString("location"),
                AttendanceStatus = reader.GetString("attendance_status")
            });
        }
    }

    private async Task LoadContributionHistoryAsync(MySqlConnection connection, int memberId)
    {
        ContributionHistory = [];

        const string sql = """
            SELECT c.contribution_id,
                   c.receipt_number,
                   ct.type_name,
                   c.amount,
                   c.contribution_date,
                   c.payment_method
            FROM contributions c
            INNER JOIN contribution_types ct
                ON c.contribution_type_id = ct.contribution_type_id
            WHERE c.member_id = @memberId
            ORDER BY c.contribution_date DESC;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@memberId", memberId);

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            ContributionHistory.Add(new ContributionHistoryRow
            {
                ContributionId = reader.GetInt32("contribution_id"),
                ReceiptNumber = reader.GetString("receipt_number"),
                TypeName = reader.GetString("type_name"),
                Amount = reader.GetDecimal("amount"),
                ContributionDate = reader.GetDateTime("contribution_date"),
                PaymentMethod = reader.GetString("payment_method")
            });
        }
    }

    private async Task LoadEventHistoryAsync(MySqlConnection connection, int memberId)
    {
        const string sql = """
            SELECT e.title, e.start_datetime, e.location, p.attendance_status
            FROM event_participants p
            INNER JOIN church_events e ON e.event_id=p.event_id
            WHERE p.member_id=@memberId
            ORDER BY e.start_datetime DESC;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@memberId", memberId);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            EventHistory.Add(new EventHistoryRow
            {
                Title = reader.GetString("title"),
                StartDateTime = reader.GetDateTime("start_datetime"),
                Location = reader.IsDBNull(reader.GetOrdinal("location")) ? null : reader.GetString("location"),
                AttendanceStatus = reader.GetString("attendance_status")
            });
        }
    }
}
