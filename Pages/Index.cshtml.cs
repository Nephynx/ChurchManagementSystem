using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using System.Globalization;

namespace ChurchOrganizationSystem.Pages;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    public IndexModel(IConfiguration configuration) => _configuration = configuration;

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    public List<ScheduleItem> UpcomingSchedule { get; set; } = [];
    public List<DashboardChart> Charts { get; set; } = [];

    public bool CanSeeMembershipDashboard =>
        User.IsInRole("Admin") || User.IsInRole("Membership Officer") || User.IsInRole("Management");

    public bool CanSeeActivityDashboard =>
        User.IsInRole("Admin") || User.IsInRole("Activity Coordinator") || User.IsInRole("Management");

    public bool CanSeeAttendanceDashboard =>
        User.IsInRole("Admin") || User.IsInRole("Activity Coordinator")
        || User.IsInRole("Attendance Officer") || User.IsInRole("Management");

    public bool CanSeeFinanceDashboard =>
        User.IsInRole("Admin") || User.IsInRole("Finance Officer") || User.IsInRole("Management");

    public bool CanSeeEventDashboard =>
        User.IsInRole("Admin") || User.IsInRole("Event Coordinator") || User.IsInRole("Management");

    public int TotalMembers { get; private set; }
    public int ActiveMembers { get; private set; }
    public int TodayActivities { get; private set; }
    public int UpcomingEvents { get; private set; }
    public int EventParticipants { get; private set; }
    public decimal TodayContributions { get; private set; }
    public decimal MonthlyContributions { get; private set; }
    public double AttendanceRate { get; private set; }

    public class ScheduleItem
    {
        public string Kind { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime StartsAt { get; set; }
        public string? Location { get; set; }
    }

    public class DashboardChart
    {
        public string Title { get; set; } = "";
        public string ValueFormat { get; set; } = "number";
        public List<DashboardChartRow> Items { get; set; } = [];
    }

    public class DashboardChartRow
    {
        public string Label { get; set; } = "";
        public decimal Value { get; set; }
        public double WidthPercent { get; set; }
        public string ValueFormat { get; set; } = "number";

        public string DisplayValue => ValueFormat switch
        {
            "currency" => CurrencyFormat.PhilippinePeso(Value),
            "percentage" => $"{Value.ToString("0.0", CultureInfo.InvariantCulture)}%",
            _ => Value.ToString("N0", CultureInfo.InvariantCulture)
        };
    }

    public async Task OnGetAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string scheduleSql = """
            SELECT kind, title, starts_at, location FROM (
                SELECT 'Activity' AS kind, title, start_datetime AS starts_at, location
                FROM church_activities
                WHERE start_datetime >= NOW() AND status IN ('Planned','Scheduled','Ongoing')
                UNION ALL
                SELECT 'Event' AS kind, title, start_datetime AS starts_at, location
                FROM church_events WHERE start_datetime >= NOW() AND status='Scheduled'
            ) AS schedule
            ORDER BY starts_at LIMIT 8;
            """;
        await using (var scheduleCommand = new MySqlCommand(scheduleSql, connection))
        await using (var scheduleReader = await scheduleCommand.ExecuteReaderAsync())
        {
            while (await scheduleReader.ReadAsync())
            {
                UpcomingSchedule.Add(new ScheduleItem
                {
                    Kind = scheduleReader.GetString("kind"),
                    Title = scheduleReader.GetString("title"),
                    StartsAt = scheduleReader.GetDateTime("starts_at"),
                    Location = scheduleReader.IsDBNull(scheduleReader.GetOrdinal("location"))
                        ? null
                        : scheduleReader.GetString("location")
                });
            }
        }

        await LoadSummaryAsync(connection);
        await LoadChartsAsync(connection);
    }

    private async Task LoadSummaryAsync(MySqlConnection connection)
    {
        const string sql = """
            SELECT
                (SELECT COUNT(*) FROM members) AS total_members,
                (SELECT COUNT(*) FROM members WHERE membership_status = 'Active') AS active_members,
                (SELECT COUNT(*) FROM church_activities
                 WHERE start_datetime >= CURDATE()
                   AND start_datetime < CURDATE() + INTERVAL 1 DAY
                   AND status IN ('Planned', 'Scheduled', 'Ongoing')) AS today_activities,
                (SELECT COUNT(*) FROM church_events
                 WHERE start_datetime >= NOW() AND status = 'Scheduled') AS upcoming_events,
                (SELECT COUNT(*) FROM event_participants
                 WHERE attendance_status <> 'Cancelled') AS event_participants,
                (SELECT COALESCE(SUM(amount), 0) FROM contributions
                 WHERE contribution_date >= CURDATE()
                   AND contribution_date < CURDATE() + INTERVAL 1 DAY) AS today_contributions,
                (SELECT COALESCE(SUM(amount), 0) FROM contributions
                 WHERE contribution_date >= DATE_FORMAT(CURDATE(), '%Y-%m-01')
                   AND contribution_date < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')) AS monthly_contributions,
                (SELECT COALESCE(
                    ROUND(
                        100.0 * SUM(attendance_status = 'Present')
                        / NULLIF(SUM(attendance_status IN ('Present', 'Absent', 'Late')), 0),
                        1),
                    0)
                 FROM activity_attendance) AS attendance_rate;
            """;

        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            throw new InvalidOperationException("The dashboard summary query returned no result.");

        TotalMembers = Convert.ToInt32(reader["total_members"]);
        ActiveMembers = Convert.ToInt32(reader["active_members"]);
        TodayActivities = Convert.ToInt32(reader["today_activities"]);
        UpcomingEvents = Convert.ToInt32(reader["upcoming_events"]);
        EventParticipants = Convert.ToInt32(reader["event_participants"]);
        TodayContributions = Convert.ToDecimal(reader["today_contributions"]);
        MonthlyContributions = Convert.ToDecimal(reader["monthly_contributions"]);
        AttendanceRate = Convert.ToDouble(reader["attendance_rate"]);
    }

    private async Task LoadChartsAsync(MySqlConnection connection)
    {
        if (CanSeeMembershipDashboard)
        {
            const string membersByGroupSql = """
                SELECT g.group_name AS label, COUNT(mg.member_id) AS chart_value
                FROM church_groups g
                LEFT JOIN member_groups mg ON mg.group_id = g.group_id
                GROUP BY g.group_id, g.group_name
                ORDER BY chart_value DESC, g.group_name
                LIMIT 8;
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Members by Group", membersByGroupSql));

            const string membersByTypeSql = """
                SELECT mt.type_name AS label, COUNT(m.member_id) AS chart_value
                FROM member_types mt
                LEFT JOIN members m ON m.member_type_id = mt.member_type_id
                GROUP BY mt.member_type_id, mt.type_name
                ORDER BY chart_value DESC, mt.type_name
                LIMIT 8;
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Members by Type", membersByTypeSql));
        }

        if (CanSeeActivityDashboard)
        {
            const string activitiesByMonthSql = """
                SELECT DATE_FORMAT(start_datetime, '%b %Y') AS label, COUNT(*) AS chart_value
                FROM church_activities
                WHERE start_datetime >= DATE_FORMAT(CURDATE() - INTERVAL 5 MONTH, '%Y-%m-01')
                  AND start_datetime < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                  AND status <> 'Cancelled'
                GROUP BY DATE_FORMAT(start_datetime, '%b %Y')
                ORDER BY MIN(start_datetime);
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Activities per Month", activitiesByMonthSql));
        }

        if (CanSeeAttendanceDashboard)
        {
            const string monthlyAttendanceSql = """
                SELECT DATE_FORMAT(a.start_datetime, '%b %Y') AS label,
                       COALESCE(
                           ROUND(
                               100.0 * SUM(aa.attendance_status = 'Present')
                               / NULLIF(SUM(aa.attendance_status IN ('Present', 'Absent', 'Late')), 0),
                               1),
                           0) AS chart_value
                FROM activity_attendance aa
                INNER JOIN church_activities a ON a.activity_id = aa.activity_id
                WHERE a.start_datetime >= DATE_FORMAT(CURDATE() - INTERVAL 5 MONTH, '%Y-%m-01')
                  AND a.start_datetime < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                GROUP BY DATE_FORMAT(a.start_datetime, '%b %Y')
                ORDER BY MIN(a.start_datetime);
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Monthly Attendance Rate", monthlyAttendanceSql, "percentage"));

            const string attendanceByActivitySql = """
                SELECT a.title AS label,
                       SUM(aa.attendance_status IN ('Present', 'Late')) AS chart_value
                FROM church_activities a
                INNER JOIN activity_attendance aa ON aa.activity_id = a.activity_id
                WHERE a.status <> 'Cancelled'
                GROUP BY a.activity_id, a.title, a.start_datetime
                ORDER BY a.start_datetime DESC
                LIMIT 8;
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Attendance by Activity", attendanceByActivitySql));
        }

        if (CanSeeFinanceDashboard)
        {
            const string contributionsByTypeSql = """
                SELECT ct.type_name AS label, COALESCE(SUM(c.amount), 0) AS chart_value
                FROM contribution_types ct
                LEFT JOIN contributions c ON c.contribution_type_id = ct.contribution_type_id
                GROUP BY ct.contribution_type_id, ct.type_name
                ORDER BY chart_value DESC, ct.type_name
                LIMIT 8;
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Contributions by Type", contributionsByTypeSql, "currency"));

            const string contributionsByMonthSql = """
                SELECT DATE_FORMAT(contribution_date, '%b %Y') AS label,
                       COALESCE(SUM(amount), 0) AS chart_value
                FROM contributions
                WHERE contribution_date >= DATE_FORMAT(CURDATE() - INTERVAL 5 MONTH, '%Y-%m-01')
                  AND contribution_date < DATE_FORMAT(CURDATE() + INTERVAL 1 MONTH, '%Y-%m-01')
                GROUP BY DATE_FORMAT(contribution_date, '%b %Y')
                ORDER BY MIN(contribution_date);
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Monthly Contributions", contributionsByMonthSql, "currency"));
        }

        if (CanSeeEventDashboard)
        {
            const string eventParticipationSql = """
                SELECT e.title AS label, COUNT(p.participant_id) AS chart_value
                FROM church_events e
                LEFT JOIN event_participants p
                  ON p.event_id = e.event_id AND p.attendance_status <> 'Cancelled'
                GROUP BY e.event_id, e.title, e.start_datetime
                ORDER BY e.start_datetime DESC
                LIMIT 8;
                """;
            Charts.Add(await LoadChartAsync(
                connection, "Event Participation", eventParticipationSql));
        }
    }

    private static async Task<DashboardChart> LoadChartAsync(
        MySqlConnection connection,
        string title,
        string sql,
        string valueFormat = "number")
    {
        var chart = new DashboardChart
        {
            Title = title,
            ValueFormat = valueFormat
        };

        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            chart.Items.Add(new DashboardChartRow
            {
                Label = reader.GetString("label"),
                Value = Convert.ToDecimal(reader["chart_value"]),
                ValueFormat = valueFormat
            });
        }

        var maxValue = chart.Items.Count == 0 ? 0 : chart.Items.Max(item => item.Value);
        foreach (var item in chart.Items)
        {
            item.WidthPercent = maxValue <= 0
                ? 0
                : (double)(item.Value / maxValue * 100m);
        }

        return chart;
    }
}