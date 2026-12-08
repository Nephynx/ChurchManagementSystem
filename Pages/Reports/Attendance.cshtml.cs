using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ChurchOrganizationSystem.Pages.Reports;

public class AttendanceReportModel : PageModel
{
    [BindProperty(SupportsGet = true)] public string Search { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string Status { get; set; } = "";
    [BindProperty(SupportsGet = true)] public int? ActivityId { get; set; }
    [BindProperty(SupportsGet = true)] public int? GroupId { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }

    public IActionResult OnGet() => RedirectToPage(
        "/Reports/Index",
        new
        {
            section = "attendance",
            attendanceSearch = Search,
            attendanceStatus = Status,
            attendanceActivityId = ActivityId,
            attendanceGroupId = GroupId,
            attendanceFrom = From?.ToString("yyyy-MM-dd"),
            attendanceTo = To?.ToString("yyyy-MM-dd")
        });
}
