
namespace ChurchOrganizationSystem.Pages.Announcements;

public class AnnouncementRow
{
    public int AnnouncementId { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string? Author { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTime? PublishDate { get; set; }
    public DateTime CreatedAt { get; set; }
}
