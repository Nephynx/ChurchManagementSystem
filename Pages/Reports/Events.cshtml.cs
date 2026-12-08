using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ChurchOrganizationSystem.Pages.Reports;

public class EventsModel : PageModel
{
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }

    public IActionResult OnGet() => RedirectToPage(
        "/Reports/Index",
        new
        {
            section = "events",
            eventFrom = From?.ToString("yyyy-MM-dd"),
            eventTo = To?.ToString("yyyy-MM-dd")
        });
}
