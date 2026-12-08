using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ChurchOrganizationSystem.Pages.Reports;

public class ActivitiesReportModel : PageModel
{
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }
    [BindProperty(SupportsGet = true)] public int? ActivityTypeId { get; set; }
    [BindProperty(SupportsGet = true)] public string Status { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string Organizer { get; set; } = "";

    public IActionResult OnGet() => RedirectToPage(
        "/Reports/Index",
        new
        {
            section = "activities",
            activityFrom = From?.ToString("yyyy-MM-dd"),
            activityTo = To?.ToString("yyyy-MM-dd"),
            activityTypeId = ActivityTypeId,
            activityStatus = Status,
            activityOrganizer = Organizer
        });
}
