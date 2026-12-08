
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using Microsoft.AspNetCore.Mvc;

namespace ChurchOrganizationSystem.Pages.Reports;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    public IndexModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'DefaultConnection' was not found.");

    public int TotalMembers { get; set; }
    public int ActiveMembers { get; set; }
    public int InactiveMembers { get; set; }
    public int TotalCategories { get; set; }
    public int TotalGroups { get; set; }
    public int TotalActivities { get; set; }
    public int ScheduledActivities { get; set; }
    public int CompletedActivities { get; set; }
    public int CancelledActivities { get; set; }
    public int TodayActivities { get; set; }
    public int ActivitiesThisMonth { get; set; }
    public int UpcomingEvents { get; set; }
    public int EventParticipants { get; set; }
    public int EventsThisMonth { get; set; }
    public int EventParticipantsThisMonth { get; set; }
    public decimal TodayContributions { get; set; }
    public decimal MonthlyContributions { get; set; }
    public int TotalAttendanceRecords { get; set; }
    public int PresentCount { get; set; }
    public int AbsentCount { get; set; }
    public int LateCount { get; set; }
    public int ExcusedCount { get; set; }
    public decimal TotalContributions { get; set; }
    public int TotalContributionTransactions { get; set; }
    [BindProperty(SupportsGet = true)]
    public string? Section { get; set; } = "overview";

    public bool CanViewOrganizationSummary =>
        User.IsInRole("Admin")
        || User.IsInRole("Management");

    public bool CanViewMembershipReport =>
        User.IsInRole("Admin")
        || User.IsInRole("Membership Officer")
        || User.IsInRole("Management");

    public bool CanViewContributionsReport =>
        User.IsInRole("Admin")
        || User.IsInRole("Finance Officer")
        || User.IsInRole("Management");

    public bool CanViewActivitiesReport =>
        User.IsInRole("Admin")
        || User.IsInRole("Activity Coordinator")
        || User.IsInRole("Management");

    public bool CanViewAttendanceReport =>
        User.IsInRole("Admin")
        || User.IsInRole("Activity Coordinator")
        || User.IsInRole("Attendance Officer")
        || User.IsInRole("Management");

    public bool CanViewEventsReport =>
        User.IsInRole("Admin")
        || User.IsInRole("Event Coordinator")
        || User.IsInRole("Management");

    [BindProperty(SupportsGet = true)] public DateTime? ActivityFrom { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? ActivityTo { get; set; }
    [BindProperty(SupportsGet = true)] public int? ActivityTypeId { get; set; }
    [BindProperty(SupportsGet = true)] public string? ActivityStatus { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ActivityOrganizer { get; set; } = "";

    [BindProperty(SupportsGet = true)] public string? AttendanceSearch { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? AttendanceStatus { get; set; } = "";
    [BindProperty(SupportsGet = true)] public int? AttendanceActivityId { get; set; }
    [BindProperty(SupportsGet = true)] public int? AttendanceGroupId { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? AttendanceFrom { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? AttendanceTo { get; set; }

    [BindProperty(SupportsGet = true)] public DateTime? EventFrom { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? EventTo { get; set; }

    public List<SelectListItem> ActivityTypeOptions { get; set; } = [];
    public List<ActivityReportRow> ActivityReportRows { get; set; } = [];
    public string? ActivityReportError { get; set; }

    public List<SelectListItem> AttendanceActivityOptions { get; set; } = [];
    public List<SelectListItem> AttendanceGroupOptions { get; set; } = [];
    public List<AttendanceReportRow> AttendanceReportRows { get; set; } = [];
    public List<MonthlyAttendanceReportRow> AttendanceMonthlyRows { get; set; } = [];
    public string? AttendanceReportError { get; set; }

    public int EventReportTotal { get; set; }
    public int EventReportScheduled { get; set; }
    public int EventReportCompleted { get; set; }
    public int EventReportCancelled { get; set; }
    public int EventReportRegistrations { get; set; }
    public int EventReportPresent { get; set; }
    public int EventReportAbsent { get; set; }
    public int EventReportCancelledRegistrations { get; set; }
    public List<EventReportRow> EventReportRows { get; set; } = [];
    public string? EventReportError { get; set; }

    public List<TrendChartRow> MembersByGroup { get; set; } = [];
    public List<TrendChartRow> MembersByType { get; set; } = [];
    public List<TrendChartRow> ActivitiesByMonth { get; set; } = [];
    public List<TrendChartRow> AttendanceByMonth { get; set; } = [];
    public List<TrendChartRow> AttendanceByActivity { get; set; } = [];
    public List<TrendChartRow> ContributionsByType { get; set; } = [];
    public List<TrendChartRow> ContributionsByMonth { get; set; } = [];
    public List<TrendChartRow> EventParticipation { get; set; } = [];

    public int ActivityReportPresent => ActivityReportRows.Sum(row => row.Present);
    public int ActivityReportAbsent => ActivityReportRows.Sum(row => row.Absent);
    public int ActivityReportLate => ActivityReportRows.Sum(row => row.Late);
    public int AttendanceReportPresent => AttendanceReportRows.Count(row => row.Status == "Present");
    public int AttendanceReportAbsent => AttendanceReportRows.Count(row => row.Status == "Absent");
    public int AttendanceReportLate => AttendanceReportRows.Count(row => row.Status == "Late");
    public int AttendanceReportExcused => AttendanceReportRows.Count(row => row.Status == "Excused");
    public double AttendanceReportRate =>
        AttendanceReportPresent + AttendanceReportAbsent + AttendanceReportLate == 0
            ? 0
            : Math.Round(AttendanceReportPresent * 100.0
                / (AttendanceReportPresent + AttendanceReportAbsent + AttendanceReportLate), 1);
    public double EventReportAttendanceRate =>
        EventReportPresent + EventReportAbsent == 0
            ? 0
            : Math.Round(EventReportPresent * 100.0
                / (EventReportPresent + EventReportAbsent), 1);

    public double AttendanceRate =>
        TotalAttendanceRecords == 0
            ? 0
            : Math.Round(PresentCount * 100.0 / TotalAttendanceRecords, 1);

    public class GroupSummaryRow
    {
        public string GroupName { get; set; } = "";
        public string? LeaderName { get; set; }
        public int MemberCount { get; set; }
    }

    public class ActivitySummaryRow
    {
        public int ActivityId { get; set; }
        public string Title { get; set; } = "";
        public DateTime StartDateTime { get; set; }
        public string Status { get; set; } = "";
        public int PresentCount { get; set; }
        public int AbsentCount { get; set; }
        public int LateCount { get; set; }
    }

    public class ContributionTypeSummaryRow
    {
        public string TypeName { get; set; } = "";
        public int TransactionCount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class ContributionDateSummaryRow
    {
        public DateTime ContributionDate { get; set; }
        public int TransactionCount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class ContributionMethodSummaryRow
    {
        public string PaymentMethod { get; set; } = "";
        public int TransactionCount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class ContributionByMemberRow
    {
        public string MembershipNumber { get; set; } = "";
        public string MemberName { get; set; } = "";
        public int TransactionCount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class MonthlyContributionSummaryRow
    {
        public DateTime Month { get; set; }
        public int TransactionCount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class MemberTypeSummaryRow
    {
        public string TypeName { get; set; } = "";
        public int MemberCount { get; set; }
    }

    public class NewMemberRow
    {
        public string MembershipNumber { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? MemberType { get; set; }
        public DateTime DateJoined { get; set; }
    }

    public class ActivityReportRow
    {
        public string Title { get; set; } = "";
        public string? ActivityNumber { get; set; }
        public string? TypeName { get; set; }
        public DateTime StartDateTime { get; set; }
        public string? Organizer { get; set; }
        public string Status { get; set; } = "";
        public int Present { get; set; }
        public int Absent { get; set; }
        public int Late { get; set; }
    }

    public class AttendanceReportRow
    {
        public string Activity { get; set; } = "";
        public DateTime ActivityDate { get; set; }
        public string MembershipNumber { get; set; } = "";
        public string MemberName { get; set; } = "";
        public string Groups { get; set; } = "";
        public string Status { get; set; } = "";
    }

    public class MonthlyAttendanceReportRow
    {
        public DateTime Month { get; set; }
        public int Present { get; set; }
        public int Absent { get; set; }
        public int Late { get; set; }
        public int Excused { get; set; }
        public double Rate => Present + Absent + Late == 0
            ? 0
            : Math.Round(Present * 100.0 / (Present + Absent + Late), 1);
    }

    public class EventReportRow
    {
        public int EventId { get; set; }
        public string Title { get; set; } = "";
        public DateTime StartDateTime { get; set; }
        public string Status { get; set; } = "";
        public int Registered { get; set; }
        public int Present { get; set; }
        public int Absent { get; set; }
        public int Cancelled { get; set; }
        public double AttendanceRate => Present + Absent == 0
            ? 0
            : Math.Round(Present * 100.0 / (Present + Absent), 1);
    }

    public class TrendChartRow
    {
        public string Label { get; set; } = "";
        public decimal Value { get; set; }
        public double WidthPercent { get; set; }
    }

    [BindProperty(SupportsGet = true)]
    public DateTime? NewMembersFrom { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? NewMembersTo { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ContributionMemberSearch { get; set; } = "";

    public List<GroupSummaryRow> GroupSummaries { get; set; } = [];
    public List<ActivitySummaryRow> ActivitySummaries { get; set; } = [];
    public List<ContributionTypeSummaryRow> ContributionTypeSummaries { get; set; } = [];
    public List<ContributionDateSummaryRow> ContributionDateSummaries { get; set; } = [];
    public List<ContributionMethodSummaryRow> ContributionMethodSummaries { get; set; } = [];
    public List<ContributionByMemberRow> ContributionByMemberSummaries { get; set; } = [];
    public List<MonthlyContributionSummaryRow> MonthlyContributionSummaries { get; set; } = [];
    public List<MemberTypeSummaryRow> MemberTypeSummaries { get; set; } = [];
    public List<NewMemberRow> NewMembers { get; set; } = [];
    public int NewMemberCount { get; set; }

    public async Task OnGetAsync()
    {
        Section = string.IsNullOrWhiteSpace(Section) ? "overview" : Section.Trim();
        if (!CanViewSection(Section))
        {
            Section = GetDefaultSection();
        }

        if (Section == "activities")
        {
            await LoadActivityReportAsync();
            await LoadActivityTrendAsync();
            return;
        }
        if (Section == "attendance")
        {
            await LoadAttendanceReportAsync();
            await LoadAttendanceTrendsAsync();
            return;
        }
        if (Section == "events")
        {
            await LoadEventReportAsync();
            await LoadEventTrendAsync();
            return;
        }

        if (Section is not ("contributions" or "members"))
        {
            Section = "overview";
        }
        NewMembersFrom ??= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        NewMembersTo ??= DateTime.Today;
        if (NewMembersFrom.Value.Date > NewMembersTo.Value.Date)
        {
            ModelState.AddModelError(nameof(NewMembersFrom), "The start date must not be after the end date.");
            return;
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string totalsSql = """
            SELECT
                (SELECT COUNT(*) FROM members) AS total_members,
                (SELECT COUNT(*) FROM members
                    WHERE membership_status = 'Active') AS active_members,
                (SELECT COUNT(*) FROM members
                    WHERE membership_status = 'Inactive') AS inactive_members,
                (SELECT COUNT(*) FROM member_categories) AS total_categories,
                (SELECT COUNT(*) FROM church_groups) AS total_groups,
                (SELECT COUNT(*) FROM church_activities) AS total_activities,
                (SELECT COUNT(*) FROM church_activities
                    WHERE status = 'Scheduled') AS scheduled_activities,
                (SELECT COUNT(*) FROM church_activities
                    WHERE status = 'Completed') AS completed_activities,
                (SELECT COUNT(*) FROM church_activities
                    WHERE status = 'Cancelled') AS cancelled_activities,
                (SELECT COUNT(*) FROM activity_attendance
                    WHERE attendance_status IN ('Present','Absent','Late'))
                    AS total_attendance,
                (SELECT COUNT(*) FROM activity_attendance
                    WHERE attendance_status = 'Present') AS present_count,
                (SELECT COUNT(*) FROM activity_attendance
                    WHERE attendance_status = 'Absent') AS absent_count,
                (SELECT COUNT(*) FROM activity_attendance
                    WHERE attendance_status = 'Late') AS late_count,
                (SELECT COUNT(*) FROM activity_attendance
                    WHERE attendance_status = 'Excused') AS excused_count;
            """;

        await using (var command = new MySqlCommand(totalsSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                TotalMembers = reader.GetInt32("total_members");
                ActiveMembers = reader.GetInt32("active_members");
                InactiveMembers = reader.GetInt32("inactive_members");
                TotalCategories = reader.GetInt32("total_categories");
                TotalGroups = reader.GetInt32("total_groups");
                TotalActivities = reader.GetInt32("total_activities");
                ScheduledActivities = reader.GetInt32("scheduled_activities");
                CompletedActivities = reader.GetInt32("completed_activities");
                CancelledActivities = reader.GetInt32("cancelled_activities");
                TotalAttendanceRecords = reader.GetInt32("total_attendance");
                PresentCount = reader.GetInt32("present_count");
                AbsentCount = reader.GetInt32("absent_count");
                LateCount = reader.GetInt32("late_count");
                ExcusedCount = reader.GetInt32("excused_count");
            }
        }

        const string monthlyOperationsSql = """
            SELECT
                (SELECT COUNT(*) FROM church_activities
                 WHERE DATE(start_datetime) = CURDATE()
                   AND status <> 'Cancelled') AS today_activities,
                (SELECT COUNT(*) FROM church_activities
                 WHERE start_datetime >= DATE_FORMAT(CURDATE(), '%Y-%m-01')
                   AND start_datetime < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                   AND status <> 'Cancelled') AS activities_this_month,
                (SELECT COUNT(*) FROM church_events
                 WHERE start_datetime >= NOW()
                   AND status = 'Scheduled') AS upcoming_events,
                (SELECT COUNT(*) FROM event_participants
                 WHERE attendance_status <> 'Cancelled') AS event_participants,
                (SELECT COUNT(*) FROM church_events
                 WHERE start_datetime >= DATE_FORMAT(CURDATE(), '%Y-%m-01')
                   AND start_datetime < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                   AND status <> 'Cancelled') AS events_this_month,
                (SELECT COUNT(*) FROM event_participants p
                 INNER JOIN church_events e ON e.event_id = p.event_id
                 WHERE e.start_datetime >= DATE_FORMAT(CURDATE(), '%Y-%m-01')
                   AND e.start_datetime < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                   AND e.status <> 'Cancelled'
                   AND p.attendance_status <> 'Cancelled') AS event_participants_this_month,
                (SELECT COALESCE(SUM(amount), 0) FROM contributions
                 WHERE contribution_date >= CURDATE()
                   AND contribution_date < CURDATE() + INTERVAL 1 DAY) AS today_contributions,
                (SELECT COALESCE(SUM(amount), 0) FROM contributions
                 WHERE contribution_date >= DATE_FORMAT(CURDATE(), '%Y-%m-01')
                   AND contribution_date < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')) AS monthly_contributions;
            """;
        await using (var command = new MySqlCommand(monthlyOperationsSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                TodayActivities = reader.GetInt32("today_activities");
                ActivitiesThisMonth = reader.GetInt32("activities_this_month");
                UpcomingEvents = reader.GetInt32("upcoming_events");
                EventParticipants = reader.GetInt32("event_participants");
                EventsThisMonth = reader.GetInt32("events_this_month");
                EventParticipantsThisMonth = reader.GetInt32("event_participants_this_month");
                TodayContributions = reader.GetDecimal("today_contributions");
                MonthlyContributions = reader.GetDecimal("monthly_contributions");
            }
        }

        const string memberTypesSql = """
            SELECT mt.type_name, COUNT(m.member_id) AS member_count
            FROM member_types mt
            LEFT JOIN members m ON m.member_type_id=mt.member_type_id
            GROUP BY mt.member_type_id, mt.type_name
            ORDER BY mt.type_name;
            """;
        await using (var command = new MySqlCommand(memberTypesSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                MemberTypeSummaries.Add(new MemberTypeSummaryRow
                {
                    TypeName = reader.GetString("type_name"),
                    MemberCount = Convert.ToInt32(reader["member_count"])
                });
        }

        const string newMembersSql = """
            SELECT m.membership_number,
                   CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) AS full_name,
                   mt.type_name, m.date_joined
            FROM members m
            LEFT JOIN member_types mt ON mt.member_type_id = m.member_type_id
            WHERE DATE(m.date_joined) >= @fromDate
              AND DATE(m.date_joined) <= @toDate
            ORDER BY m.date_joined DESC, m.last_name, m.first_name;
            """;
        await using (var command = new MySqlCommand(newMembersSql, connection))
        {
            command.Parameters.AddWithValue("@fromDate", NewMembersFrom.Value.Date);
            command.Parameters.AddWithValue("@toDate", NewMembersTo.Value.Date);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                NewMembers.Add(new NewMemberRow
                {
                    MembershipNumber = reader.GetString("membership_number"),
                    FullName = reader.GetString("full_name"),
                    MemberType = reader.IsDBNull(reader.GetOrdinal("type_name")) ? null : reader.GetString("type_name"),
                    DateJoined = reader.GetDateTime("date_joined")
                });
            }
        }
        NewMemberCount = NewMembers.Count;

        const string contributionByMemberSql = """
            SELECT m.membership_number,
                   CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) AS member_name,
                   COUNT(c.contribution_id) AS transaction_count,
                   COALESCE(SUM(c.amount), 0) AS total_amount
            FROM contributions c
            INNER JOIN members m ON m.member_id = c.member_id
            WHERE @search <> ''
              AND (m.membership_number LIKE @pattern
                   OR CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) LIKE @pattern)
            GROUP BY m.member_id, m.membership_number,
                     m.first_name, m.middle_name, m.last_name
            ORDER BY total_amount DESC, m.last_name, m.first_name
            LIMIT 50;
            """;
        await using (var command = new MySqlCommand(contributionByMemberSql, connection))
        {
            var search = (ContributionMemberSearch ?? "").Trim();
            command.Parameters.AddWithValue("@search", search);
            command.Parameters.AddWithValue("@pattern", $"%{search}%");
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                ContributionByMemberSummaries.Add(new ContributionByMemberRow
                {
                    MembershipNumber = reader.GetString("membership_number"),
                    MemberName = reader.GetString("member_name"),
                    TransactionCount = reader.GetInt32("transaction_count"),
                    TotalAmount = reader.GetDecimal("total_amount")
                });
            }
        }

        const string contributionTotalsSql = """
            SELECT
                COUNT(*) AS transaction_count,
                COALESCE(SUM(amount), 0) AS total_amount
            FROM contributions;
            """;

        await using (var command =
            new MySqlCommand(contributionTotalsSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                TotalContributionTransactions =
                    reader.GetInt32("transaction_count");

                TotalContributions =
                    reader.GetDecimal("total_amount");
            }
        }

        const string contributionTypesSql = """
            SELECT
                ct.type_name,
                COUNT(c.contribution_id) AS transaction_count,
                COALESCE(SUM(c.amount), 0) AS total_amount
            FROM contribution_types ct
            LEFT JOIN contributions c
                ON c.contribution_type_id = ct.contribution_type_id
            GROUP BY ct.contribution_type_id, ct.type_name
            ORDER BY total_amount DESC, ct.type_name;
            """;

        await using (var command =
            new MySqlCommand(contributionTypesSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                ContributionTypeSummaries.Add(new ContributionTypeSummaryRow
                {
                    TypeName = reader.GetString("type_name"),
                    TransactionCount = Convert.ToInt32(
                        reader["transaction_count"]),
                    TotalAmount = reader.GetDecimal("total_amount")
                });
            }
        }

        const string contributionDatesSql = """
            SELECT
                DATE(contribution_date) AS contribution_day,
                COUNT(*) AS transaction_count,
                COALESCE(SUM(amount), 0) AS total_amount
            FROM contributions
            GROUP BY DATE(contribution_date)
            ORDER BY contribution_day DESC
            LIMIT 10;
            """;

        await using (var command =
            new MySqlCommand(contributionDatesSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                ContributionDateSummaries.Add(new ContributionDateSummaryRow
                {
                    ContributionDate = reader.GetDateTime("contribution_day"),
                    TransactionCount = Convert.ToInt32(
                        reader["transaction_count"]),
                    TotalAmount = reader.GetDecimal("total_amount")
                });
            }
        }

        const string contributionMethodsSql = """
            SELECT payment_method, COUNT(*) AS transaction_count,
                   COALESCE(SUM(amount),0) AS total_amount
            FROM contributions
            GROUP BY payment_method
            ORDER BY total_amount DESC, payment_method;
            """;
        await using (var command = new MySqlCommand(contributionMethodsSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                ContributionMethodSummaries.Add(new ContributionMethodSummaryRow
                {
                    PaymentMethod = reader.GetString("payment_method"),
                    TransactionCount = Convert.ToInt32(reader["transaction_count"]),
                    TotalAmount = reader.GetDecimal("total_amount")
                });
        }

        const string monthlyContributionsSql = """
            SELECT CAST(DATE_FORMAT(contribution_date, '%Y-%m-01') AS DATE) AS month_start,
                   COUNT(*) AS transaction_count, COALESCE(SUM(amount),0) AS total_amount
            FROM contributions
            WHERE contribution_date >= DATE_FORMAT(CURDATE() - INTERVAL 11 MONTH, '%Y-%m-01')
            GROUP BY month_start
            ORDER BY month_start DESC;
            """;
        await using (var command = new MySqlCommand(monthlyContributionsSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                MonthlyContributionSummaries.Add(new MonthlyContributionSummaryRow
                {
                    Month = reader.GetDateTime("month_start"),
                    TransactionCount = Convert.ToInt32(reader["transaction_count"]),
                    TotalAmount = reader.GetDecimal("total_amount")
                });
        }

        const string groupsSql = """
            SELECT g.group_name, g.leader_name,
                   COUNT(mg.member_id) AS member_count
            FROM church_groups g
            LEFT JOIN member_groups mg ON mg.group_id = g.group_id
            GROUP BY g.group_id, g.group_name, g.leader_name
            ORDER BY g.group_name;
            """;

        await using (var command = new MySqlCommand(groupsSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                GroupSummaries.Add(new GroupSummaryRow
                {
                    GroupName = reader.GetString("group_name"),
                    LeaderName = reader.IsDBNull(reader.GetOrdinal("leader_name"))
                        ? null : reader.GetString("leader_name"),
                    MemberCount = reader.GetInt32("member_count")
                });
            }
        }

        const string activitiesSql = """
            SELECT a.activity_id, a.title, a.start_datetime, a.status,
                   COALESCE(SUM(
                       CASE WHEN aa.attendance_status = 'Present'
                       THEN 1 ELSE 0 END), 0) AS present_count,
                   COALESCE(SUM(
                       CASE WHEN aa.attendance_status = 'Absent'
                       THEN 1 ELSE 0 END), 0) AS absent_count
                   ,COALESCE(SUM(
                       CASE WHEN aa.attendance_status = 'Late'
                       THEN 1 ELSE 0 END), 0) AS late_count
            FROM church_activities a
            LEFT JOIN activity_attendance aa
                ON aa.activity_id = a.activity_id
            GROUP BY a.activity_id, a.title, a.start_datetime, a.status
            ORDER BY a.start_datetime DESC
            LIMIT 10;
            """;

        await using (var command = new MySqlCommand(activitiesSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                ActivitySummaries.Add(new ActivitySummaryRow
                {
                    ActivityId = reader.GetInt32("activity_id"),
                    Title = reader.GetString("title"),
                    StartDateTime = reader.GetDateTime("start_datetime"),
                    Status = reader.GetString("status"),
                    PresentCount = Convert.ToInt32(reader["present_count"]),
                    AbsentCount = Convert.ToInt32(reader["absent_count"])
                    ,
                    LateCount = Convert.ToInt32(reader["late_count"])
                });
            }
        }

        if (Section == "overview")
        {
            await LoadOrganizationTrendChartsAsync(connection);
        }
        else
        {
            await LoadContributionTrendChartsAsync(connection);
        }
    }

    private bool CanViewSection(string? section) => section switch
        {
            "overview" => CanViewOrganizationSummary,
            "members" => CanViewMembershipReport,
            "contributions" => CanViewContributionsReport,
            "activities" => CanViewActivitiesReport,
            "attendance" => CanViewAttendanceReport,
            "events" => CanViewEventsReport,
            _ => false
        };

    private string GetDefaultSection()
    {
        if (CanViewOrganizationSummary)
            return "overview";
        if (CanViewMembershipReport)
            return "members";
        if (CanViewActivitiesReport)
            return "activities";
        if (CanViewAttendanceReport)
            return "attendance";
        if (CanViewEventsReport)
            return "events";
        return "contributions";
    }

        private async Task LoadActivityReportAsync()
        {
            if (ActivityFrom.HasValue && ActivityTo.HasValue
                && ActivityFrom.Value.Date > ActivityTo.Value.Date)
            {
                ActivityReportError = "The start date must not be after the end date.";
                return;
            }

            var activityStatus = (ActivityStatus ?? "").Trim();
            if (activityStatus.Length > 0
                && activityStatus is not ("Planned" or "Scheduled" or "Ongoing"
                    or "Completed" or "Cancelled"))
            {
                ActivityReportError = "Select a valid activity status.";
                return;
            }

            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            const string typeSql = """
                SELECT activity_type_id, type_name
                FROM activity_types
                ORDER BY type_name;
                """;
            await using (var command = new MySqlCommand(typeSql, connection))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    ActivityTypeOptions.Add(new SelectListItem(
                        reader.GetString("type_name"),
                        reader.GetInt32("activity_type_id").ToString()));
                }
            }

            const string sql = """
                SELECT a.title, a.activity_number, t.type_name, a.start_datetime,
                       a.organizer, a.status,
                       SUM(aa.attendance_status = 'Present') AS present_count,
                       SUM(aa.attendance_status = 'Absent') AS absent_count,
                       SUM(aa.attendance_status = 'Late') AS late_count
                FROM church_activities a
                LEFT JOIN activity_types t ON t.activity_type_id = a.activity_type_id
                LEFT JOIN activity_attendance aa ON aa.activity_id = a.activity_id
                WHERE (@fromDate IS NULL OR DATE(a.start_datetime) >= @fromDate)
                  AND (@toDate IS NULL OR DATE(a.start_datetime) <= @toDate)
                  AND (@activityTypeId IS NULL OR a.activity_type_id = @activityTypeId)
                  AND (@status = '' OR a.status = @status)
                  AND (@organizer = '' OR COALESCE(a.organizer, '') LIKE @organizerPattern)
                GROUP BY a.activity_id, a.title, a.activity_number, t.type_name,
                         a.start_datetime, a.organizer, a.status
                ORDER BY a.start_datetime DESC;
                """;

            await using var reportCommand = new MySqlCommand(sql, connection);
            reportCommand.Parameters.AddWithValue(
                "@fromDate", ActivityFrom.HasValue ? ActivityFrom.Value.Date : DBNull.Value);
            reportCommand.Parameters.AddWithValue(
                "@toDate", ActivityTo.HasValue ? ActivityTo.Value.Date : DBNull.Value);
            reportCommand.Parameters.AddWithValue(
                "@activityTypeId", ActivityTypeId.HasValue ? ActivityTypeId.Value : DBNull.Value);
            reportCommand.Parameters.AddWithValue("@status", activityStatus);
            var organizer = (ActivityOrganizer ?? "").Trim();
            reportCommand.Parameters.AddWithValue("@organizer", organizer);
            reportCommand.Parameters.AddWithValue("@organizerPattern", $"%{organizer}%");

            await using var rows = await reportCommand.ExecuteReaderAsync();
            while (await rows.ReadAsync())
            {
                ActivityReportRows.Add(new ActivityReportRow
                {
                    Title = rows.GetString("title"),
                    ActivityNumber = rows.IsDBNull(rows.GetOrdinal("activity_number"))
                        ? null
                        : rows.GetString("activity_number"),
                    TypeName = rows.IsDBNull(rows.GetOrdinal("type_name"))
                        ? null
                        : rows.GetString("type_name"),
                    StartDateTime = rows.GetDateTime("start_datetime"),
                    Organizer = rows.IsDBNull(rows.GetOrdinal("organizer"))
                        ? null
                        : rows.GetString("organizer"),
                    Status = rows.GetString("status"),
                    Present = Convert.ToInt32(rows["present_count"] == DBNull.Value ? 0 : rows["present_count"]),
                    Absent = Convert.ToInt32(rows["absent_count"] == DBNull.Value ? 0 : rows["absent_count"]),
                    Late = Convert.ToInt32(rows["late_count"] == DBNull.Value ? 0 : rows["late_count"])
                });
            }
        }

        private async Task LoadAttendanceReportAsync()
        {
            if (AttendanceFrom.HasValue && AttendanceTo.HasValue
                && AttendanceFrom.Value.Date > AttendanceTo.Value.Date)
            {
                AttendanceReportError = "The start date must not be after the end date.";
                return;
            }

            var attendanceStatus = (AttendanceStatus ?? "").Trim();
            if (attendanceStatus.Length > 0
                && attendanceStatus is not ("Present" or "Absent" or "Late" or "Excused"))
            {
                AttendanceReportError = "Select a valid attendance status.";
                return;
            }

            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();
            await LoadAttendanceOptionsAsync(connection);

            const string sql = """
                SELECT a.title, a.start_datetime, m.membership_number,
                       CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) AS member_name,
                       COALESCE(GROUP_CONCAT(DISTINCT g.group_name ORDER BY g.group_name SEPARATOR ', '), '') AS group_names,
                       aa.attendance_status
                FROM activity_attendance aa
                INNER JOIN church_activities a ON a.activity_id = aa.activity_id
                INNER JOIN members m ON m.member_id = aa.member_id
                LEFT JOIN member_groups mg ON mg.member_id = m.member_id
                LEFT JOIN church_groups g ON g.group_id = mg.group_id
                WHERE (@search = '' OR m.membership_number LIKE @pattern
                       OR CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) LIKE @pattern
                       OR a.title LIKE @pattern)
                  AND (@status = '' OR aa.attendance_status = @status)
                  AND (@activityId IS NULL OR a.activity_id = @activityId)
                  AND (@groupId IS NULL OR EXISTS (
                        SELECT 1 FROM member_groups filter_group
                        WHERE filter_group.member_id = m.member_id
                          AND filter_group.group_id = @groupId))
                  AND (@fromDate IS NULL OR DATE(a.start_datetime) >= @fromDate)
                  AND (@toDate IS NULL OR DATE(a.start_datetime) <= @toDate)
                GROUP BY a.activity_id, a.title, a.start_datetime, m.member_id,
                         m.membership_number, m.first_name, m.middle_name, m.last_name,
                         aa.attendance_status
                ORDER BY a.start_datetime DESC, m.last_name, m.first_name;
                """;

            await using (var command = new MySqlCommand(sql, connection))
            {
                AddAttendanceFilters(command);
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    AttendanceReportRows.Add(new AttendanceReportRow
                    {
                        Activity = reader.GetString("title"),
                        ActivityDate = reader.GetDateTime("start_datetime"),
                        MembershipNumber = reader.GetString("membership_number"),
                        MemberName = reader.GetString("member_name"),
                        Groups = reader.GetString("group_names"),
                        Status = reader.GetString("attendance_status")
                    });
                }
            }

            const string monthlySql = """
                SELECT CAST(DATE_FORMAT(a.start_datetime, '%Y-%m-01') AS DATE) AS month_start,
                       SUM(aa.attendance_status = 'Present') AS present_count,
                       SUM(aa.attendance_status = 'Absent') AS absent_count,
                       SUM(aa.attendance_status = 'Late') AS late_count,
                       SUM(aa.attendance_status = 'Excused') AS excused_count
                FROM activity_attendance aa
                INNER JOIN church_activities a ON a.activity_id = aa.activity_id
                INNER JOIN members m ON m.member_id = aa.member_id
                WHERE (@search = '' OR m.membership_number LIKE @pattern
                       OR CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) LIKE @pattern
                       OR a.title LIKE @pattern)
                  AND (@status = '' OR aa.attendance_status = @status)
                  AND (@activityId IS NULL OR a.activity_id = @activityId)
                  AND (@groupId IS NULL OR EXISTS (
                        SELECT 1 FROM member_groups filter_group
                        WHERE filter_group.member_id = m.member_id
                          AND filter_group.group_id = @groupId))
                  AND (@fromDate IS NULL OR DATE(a.start_datetime) >= @fromDate)
                  AND (@toDate IS NULL OR DATE(a.start_datetime) <= @toDate)
                GROUP BY month_start
                ORDER BY month_start DESC
                LIMIT 12;
                """;

            await using (var command = new MySqlCommand(monthlySql, connection))
            {
                AddAttendanceFilters(command);
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    AttendanceMonthlyRows.Add(new MonthlyAttendanceReportRow
                    {
                        Month = reader.GetDateTime("month_start"),
                        Present = Convert.ToInt32(reader["present_count"]),
                        Absent = Convert.ToInt32(reader["absent_count"]),
                        Late = Convert.ToInt32(reader["late_count"]),
                        Excused = Convert.ToInt32(reader["excused_count"])
                    });
                }
            }
        }

        private void AddAttendanceFilters(MySqlCommand command)
        {
            var search = (AttendanceSearch ?? "").Trim();
            command.Parameters.AddWithValue("@search", search);
            command.Parameters.AddWithValue("@pattern", $"%{search}%");
            command.Parameters.AddWithValue("@status", (AttendanceStatus ?? "").Trim());
            command.Parameters.AddWithValue(
                "@activityId", AttendanceActivityId.HasValue ? AttendanceActivityId.Value : DBNull.Value);
            command.Parameters.AddWithValue(
                "@groupId", AttendanceGroupId.HasValue ? AttendanceGroupId.Value : DBNull.Value);
            command.Parameters.AddWithValue(
                "@fromDate", AttendanceFrom.HasValue ? AttendanceFrom.Value.Date : DBNull.Value);
            command.Parameters.AddWithValue(
                "@toDate", AttendanceTo.HasValue ? AttendanceTo.Value.Date : DBNull.Value);
        }

        private async Task LoadAttendanceOptionsAsync(MySqlConnection connection)
        {
            const string activitySql = """
                SELECT activity_id, title FROM church_activities
                ORDER BY start_datetime DESC;
                """;
            await using (var command = new MySqlCommand(activitySql, connection))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    var id = reader.GetInt32("activity_id");
                    AttendanceActivityOptions.Add(new SelectListItem(
                        $"{reader.GetString("title")} ({id})",
                        id.ToString()));
                }
            }

            const string groupSql = """
                SELECT group_id, group_name FROM church_groups ORDER BY group_name;
                """;
            await using (var command = new MySqlCommand(groupSql, connection))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    AttendanceGroupOptions.Add(new SelectListItem(
                        reader.GetString("group_name"),
                        reader.GetInt32("group_id").ToString()));
                }
            }
        }

        private async Task LoadEventReportAsync()
        {
            if (EventFrom.HasValue && EventTo.HasValue
                && EventFrom.Value.Date > EventTo.Value.Date)
            {
                EventReportError = "The start date must not be after the end date.";
                return;
            }

            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            const string totalsSql = """
                SELECT COUNT(*) AS total_events,
                       SUM(status = 'Scheduled') AS scheduled_events,
                       SUM(status = 'Completed') AS completed_events,
                       SUM(status = 'Cancelled') AS cancelled_events
                FROM church_events
                WHERE (@fromDate IS NULL OR DATE(start_datetime) >= @fromDate)
                  AND (@toDate IS NULL OR DATE(start_datetime) <= @toDate);
                """;
            await using (var command = new MySqlCommand(totalsSql, connection))
            {
                AddEventDateFilters(command);
                await using var reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    EventReportTotal = Convert.ToInt32(reader["total_events"]);
                    EventReportScheduled = reader["scheduled_events"] == DBNull.Value
                        ? 0
                        : Convert.ToInt32(reader["scheduled_events"]);
                    EventReportCompleted = reader["completed_events"] == DBNull.Value
                        ? 0
                        : Convert.ToInt32(reader["completed_events"]);
                    EventReportCancelled = reader["cancelled_events"] == DBNull.Value
                        ? 0
                        : Convert.ToInt32(reader["cancelled_events"]);
                }
            }

            const string rowsSql = """
                SELECT e.event_id, e.title, e.start_datetime, e.status,
                       SUM(p.attendance_status = 'Registered') AS registered_count,
                       SUM(p.attendance_status = 'Present') AS present_count,
                       SUM(p.attendance_status = 'Absent') AS absent_count,
                       SUM(p.attendance_status = 'Cancelled') AS cancelled_count
                FROM church_events e
                LEFT JOIN event_participants p ON p.event_id = e.event_id
                WHERE (@fromDate IS NULL OR DATE(e.start_datetime) >= @fromDate)
                  AND (@toDate IS NULL OR DATE(e.start_datetime) <= @toDate)
                GROUP BY e.event_id, e.title, e.start_datetime, e.status
                ORDER BY e.start_datetime DESC;
                """;
            await using (var command = new MySqlCommand(rowsSql, connection))
            {
                AddEventDateFilters(command);
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var row = new EventReportRow
                    {
                        EventId = reader.GetInt32("event_id"),
                        Title = reader.GetString("title"),
                        StartDateTime = reader.GetDateTime("start_datetime"),
                        Status = reader.GetString("status"),
                        Registered = Convert.ToInt32(reader["registered_count"] == DBNull.Value ? 0 : reader["registered_count"]),
                        Present = Convert.ToInt32(reader["present_count"] == DBNull.Value ? 0 : reader["present_count"]),
                        Absent = Convert.ToInt32(reader["absent_count"] == DBNull.Value ? 0 : reader["absent_count"]),
                        Cancelled = Convert.ToInt32(reader["cancelled_count"] == DBNull.Value ? 0 : reader["cancelled_count"])
                    };
                    EventReportRows.Add(row);
                    EventReportRegistrations += row.Registered + row.Present + row.Absent;
                    EventReportPresent += row.Present;
                    EventReportAbsent += row.Absent;
                    EventReportCancelledRegistrations += row.Cancelled;
                }
            }
        }

        private async Task LoadOrganizationTrendChartsAsync(MySqlConnection connection)
        {
            const string groupsSql = """
                SELECT g.group_name, COUNT(mg.member_id) AS member_count
                FROM church_groups g
                LEFT JOIN member_groups mg ON mg.group_id = g.group_id
                GROUP BY g.group_id, g.group_name
                ORDER BY member_count DESC, g.group_name
                LIMIT 8;
                """;
            await LoadChartAsync(connection, groupsSql, "group_name", "member_count", MembersByGroup);

            const string typesSql = """
                SELECT mt.type_name, COUNT(m.member_id) AS member_count
                FROM member_types mt
                LEFT JOIN members m ON m.member_type_id = mt.member_type_id
                GROUP BY mt.member_type_id, mt.type_name
                ORDER BY member_count DESC, mt.type_name
                LIMIT 8;
                """;
            await LoadChartAsync(connection, typesSql, "type_name", "member_count", MembersByType);
            NormalizeBars(MembersByGroup);
            NormalizeBars(MembersByType);
        }

        private async Task LoadContributionTrendChartsAsync(MySqlConnection connection)
        {
            const string typesSql = """
                SELECT ct.type_name, COALESCE(SUM(c.amount), 0) AS total_amount
                FROM contribution_types ct
                LEFT JOIN contributions c ON c.contribution_type_id = ct.contribution_type_id
                GROUP BY ct.contribution_type_id, ct.type_name
                ORDER BY total_amount DESC, ct.type_name
                LIMIT 8;
                """;
            await LoadChartAsync(connection, typesSql, "type_name", "total_amount", ContributionsByType);

            const string monthlySql = """
                SELECT CAST(DATE_FORMAT(contribution_date, '%Y-%m-01') AS DATE) AS month_start,
                       COALESCE(SUM(amount), 0) AS total_amount
                FROM contributions
                WHERE contribution_date >= DATE_FORMAT(CURDATE() - INTERVAL 5 MONTH, '%Y-%m-01')
                  AND contribution_date < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                GROUP BY month_start
                ORDER BY month_start;
                """;
            await LoadMonthChartAsync(connection, monthlySql, "total_amount", ContributionsByMonth);
            FillMissingMonths(ContributionsByMonth);
            NormalizeBars(ContributionsByType);
            NormalizeBars(ContributionsByMonth);
        }

        private async Task LoadActivityTrendAsync()
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();
            const string sql = """
                SELECT CAST(DATE_FORMAT(start_datetime, '%Y-%m-01') AS DATE) AS month_start,
                       COUNT(*) AS activity_count
                FROM church_activities
                WHERE start_datetime >= DATE_FORMAT(CURDATE() - INTERVAL 5 MONTH, '%Y-%m-01')
                  AND start_datetime < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                  AND status <> 'Cancelled'
                GROUP BY month_start
                ORDER BY month_start;
                """;
            await LoadMonthChartAsync(connection, sql, "activity_count", ActivitiesByMonth);
            FillMissingMonths(ActivitiesByMonth);
            NormalizeBars(ActivitiesByMonth);
        }

        private async Task LoadAttendanceTrendsAsync()
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();
            const string monthlySql = """
                SELECT CAST(DATE_FORMAT(a.start_datetime, '%Y-%m-01') AS DATE) AS month_start,
                       SUM(aa.attendance_status = 'Present') AS attended,
                       SUM(aa.attendance_status IN ('Present','Absent','Late')) AS eligible
                FROM activity_attendance aa
                INNER JOIN church_activities a ON a.activity_id = aa.activity_id
                WHERE a.start_datetime >= DATE_FORMAT(CURDATE() - INTERVAL 5 MONTH, '%Y-%m-01')
                  AND a.start_datetime < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                GROUP BY month_start
                ORDER BY month_start;
                """;
            await LoadAttendanceChartAsync(connection, monthlySql, AttendanceByMonth);
            FillMissingMonths(AttendanceByMonth);

            const string activitySql = """
                SELECT a.title,
                       SUM(aa.attendance_status IN ('Present','Late')) AS attended
                FROM church_activities a
                INNER JOIN activity_attendance aa ON aa.activity_id = a.activity_id
                WHERE a.status <> 'Cancelled'
                GROUP BY a.activity_id, a.title, a.start_datetime
                ORDER BY a.start_datetime DESC
                LIMIT 8;
                """;
            await LoadChartAsync(connection, activitySql, "title", "attended", AttendanceByActivity);
            NormalizeBars(AttendanceByMonth);
            NormalizeBars(AttendanceByActivity);
        }

        private async Task LoadEventTrendAsync()
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();
            const string sql = """
                SELECT e.title, COUNT(p.participant_id) AS participant_count
                FROM church_events e
                LEFT JOIN event_participants p
                  ON p.event_id = e.event_id AND p.attendance_status <> 'Cancelled'
                GROUP BY e.event_id, e.title, e.start_datetime
                ORDER BY e.start_datetime DESC
                LIMIT 8;
                """;
            await LoadChartAsync(connection, sql, "title", "participant_count", EventParticipation);
            NormalizeBars(EventParticipation);
        }

        private static async Task LoadChartAsync(
            MySqlConnection connection,
            string sql,
            string labelColumn,
            string valueColumn,
            List<TrendChartRow> items)
        {
            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new TrendChartRow
                {
                    Label = reader.GetString(labelColumn),
                    Value = Convert.ToDecimal(reader[valueColumn])
                });
            }
        }

        private static async Task LoadMonthChartAsync(
            MySqlConnection connection,
            string sql,
            string valueColumn,
            List<TrendChartRow> items)
        {
            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new TrendChartRow
                {
                    Label = reader.GetDateTime("month_start").ToString("MMM yyyy"),
                    Value = Convert.ToDecimal(reader[valueColumn])
                });
            }
        }

        private static async Task LoadAttendanceChartAsync(
            MySqlConnection connection,
            string sql,
            List<TrendChartRow> items)
        {
            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var eligible = Convert.ToInt32(reader["eligible"]);
                var attended = Convert.ToInt32(reader["attended"]);
                items.Add(new TrendChartRow
                {
                    Label = reader.GetDateTime("month_start").ToString("MMM yyyy"),
                    Value = eligible == 0 ? 0 : Math.Round(attended * 100m / eligible, 1)
                });
            }
        }

        private static void NormalizeBars(List<TrendChartRow> items)
        {
            var maximum = items.Count == 0 ? 0 : items.Max(item => item.Value);
            foreach (var item in items)
            {
                item.WidthPercent = maximum == 0 ? 0 : (double)(item.Value * 100m / maximum);
            }
        }

        private static void FillMissingMonths(List<TrendChartRow> items)
        {
            var existingMonths = items.Select(item => item.Label).ToHashSet();
            var currentMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            for (var offset = 5; offset >= 0; offset--)
            {
                var month = currentMonth.AddMonths(-offset);
                var label = month.ToString("MMM yyyy");
                if (!existingMonths.Contains(label))
                {
                    items.Add(new TrendChartRow { Label = label, Value = 0 });
                }
            }

            items.Sort((left, right) =>
                DateTime.ParseExact(left.Label, "MMM yyyy", System.Globalization.CultureInfo.CurrentCulture)
                    .CompareTo(DateTime.ParseExact(right.Label, "MMM yyyy", System.Globalization.CultureInfo.CurrentCulture)));
        }

        private void AddEventDateFilters(MySqlCommand command)
        {
            command.Parameters.AddWithValue(
                "@fromDate", EventFrom.HasValue ? EventFrom.Value.Date : DBNull.Value);
            command.Parameters.AddWithValue(
                "@toDate", EventTo.HasValue ? EventTo.Value.Date : DBNull.Value);
        }
}
