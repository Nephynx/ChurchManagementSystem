
namespace ChurchOrganizationSystem.Pages.Members;

public class MemberRow
{
    public int MemberId { get; set; }
    public string MembershipNumber { get; set; } = "";
    public int? MemberTypeId { get; set; }
    public string? MemberTypeName { get; set; }
    public string FirstName { get; set; } = "";
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = "";
    public string? ContactNumber { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public DateTime DateJoined { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public string? Sex { get; set; }
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactNumber { get; set; }
    public string? Remarks { get; set; }
    public string MembershipStatus { get; set; } = "";
}
