
namespace ChurchOrganizationSystem.Pages.Activities;

public class ActivityRow
{
    public int ActivityId { get; set; }
    public string? ActivityNumber { get; set; }
    public int? ActivityTypeId { get; set; }
    public string? ActivityTypeName { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DateTime StartDateTime { get; set; }
    public DateTime? EndDateTime { get; set; }
    public string? Location { get; set; }
    public string? Organizer { get; set; }
    public string Status { get; set; } = "Scheduled";
    public int? ExpectedParticipants { get; set; }
}
