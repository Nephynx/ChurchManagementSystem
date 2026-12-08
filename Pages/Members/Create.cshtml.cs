using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Services;
using System.Text.Json;
using ChurchOrganizationSystem.Pages;

namespace ChurchOrganizationSystem.Pages.Members;

public class CreateModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public CreateModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    [BindProperty]
    public MemberInput Member { get; set; } = new()
    {
        DateJoined = DateTime.Today,
        MembershipStatus = "Active"
    };

    public string? ErrorMessage { get; set; }
    public List<SelectListItem> MemberTypes { get; set; } = [];

    public class MemberInput
    {
        [Range(0, int.MaxValue, ErrorMessage = "Membership number must be a non-negative integer.")]
        [Display(Name = "Membership Number")]
        [Required]
        [StringLength(20)]
        public string MembershipNumber { get; set; } = "";

        [Required]
        [StringLength(100)]
        [Display(Name = "First Name")]
        public string FirstName { get; set; } = "";

        [StringLength(100)]
        [Display(Name = "Middle Name")]
        public string? MiddleName { get; set; }

        [Required]
        [StringLength(100)]
        [Display(Name = "Last Name")]
        public string LastName { get; set; } = "";

        [StringLength(20)]
        [PhoneNumber(ErrorMessage = "Enter a valid contact number containing 7-15 digits.")]
        [Display(Name = "Contact Number")]
        public string? ContactNumber { get; set; }

        [EmailAddress]
        [StringLength(150)]
        public string? Email { get; set; }

        [StringLength(255)]
        public string? Address { get; set; }

        [DataType(DataType.Date)]
        public DateTime? DateOfBirth { get; set; }

        [StringLength(30)]
        public string? Sex { get; set; }

        [StringLength(150)]
        public string? EmergencyContactName { get; set; }

        [StringLength(30)]
        [PhoneNumber(ErrorMessage = "Enter a valid emergency contact number containing 7-15 digits.")]
        public string? EmergencyContactNumber { get; set; }

        [StringLength(2000)]
        public string? Remarks { get; set; }

        public int? MemberTypeId { get; set; }

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "Date Joined")]
        public DateTime? DateJoined { get; set; }

        [Required]
        [RegularExpression("Active|Inactive")]
        [Display(Name = "Membership Status")]
        public string MembershipStatus { get; set; } = "Active";
    }

    public async Task OnGetAsync()
    {
        Member.MembershipNumber = (await GetNextMembershipNumberAsync()).ToString();
        MemberTypes = await LoadMemberTypesAsync();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (Member.DateOfBirth.HasValue && Member.DateOfBirth.Value.Date > DateTime.Today)
            ModelState.AddModelError("Member.DateOfBirth", "Date of birth cannot be in the future.");
        if (Member.DateJoined.HasValue && Member.DateJoined.Value.Date > DateTime.Today)
            ModelState.AddModelError("Member.DateJoined", "Date joined cannot be in the future.");

        if (!ModelState.IsValid)
        {
            MemberTypes = await LoadMemberTypesAsync();
            return Page();
        }

        try
        {
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "Database connection is not configured.");

            await using var connection =
                new MySqlConnection(connectionString);

            await connection.OpenAsync();

            const string existsSql = """
                SELECT COUNT(*)
                FROM members
                WHERE membership_number = @number;
                """;

            await using var existsCommand =
                new MySqlCommand(existsSql, connection);
            existsCommand.Parameters.AddWithValue("@number", Member.MembershipNumber);

            if (Convert.ToInt64(await existsCommand.ExecuteScalarAsync()) > 0)
                Member.MembershipNumber = (await GetNextMembershipNumberAsync(connection)).ToString();

            const string sql = """
                INSERT INTO members (
                    membership_number,
                    first_name,
                    middle_name,
                    last_name,
                    contact_number,
                    email,
                    address,
                    date_of_birth,
                    sex,
                    emergency_contact_name,
                    emergency_contact_number,
                    remarks,
                    member_type_id,
                    date_joined,
                    membership_status
                )
                VALUES (
                    @number,
                    @first,
                    @middle,
                    @last,
                    @contact,
                    @email,
                    @address,
                    @dateOfBirth,
                    @sex,
                    @emergencyContactName,
                    @emergencyContactNumber,
                    @remarks,
                    @memberTypeId,
                    @dateJoined,
                    @status
                );
                """;

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@number",
                Member.MembershipNumber);
            command.Parameters.AddWithValue("@first",
                Member.FirstName.Trim());
            command.Parameters.AddWithValue("@middle",
                (object?)Member.MiddleName?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@last",
                Member.LastName.Trim());
            command.Parameters.AddWithValue("@contact",
                (object?)Member.ContactNumber?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@email",
                (object?)Member.Email?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@address",
                (object?)Member.Address?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@dateOfBirth",
                (object?)Member.DateOfBirth?.Date ?? DBNull.Value);
            command.Parameters.AddWithValue("@sex",
                (object?)Member.Sex ?? DBNull.Value);
            command.Parameters.AddWithValue("@emergencyContactName",
                (object?)Member.EmergencyContactName?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@emergencyContactNumber",
                (object?)Member.EmergencyContactNumber?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@remarks",
                (object?)Member.Remarks?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@memberTypeId",
                (object?)Member.MemberTypeId ?? DBNull.Value);
            command.Parameters.AddWithValue("@dateJoined",
                Member.DateJoined!.Value.Date);
            command.Parameters.AddWithValue("@status",
                Member.MembershipStatus);

            await command.ExecuteNonQueryAsync();
            await _audit.WriteAsync(
                "Members",
                "Create",
                $"Created member '{Member.MembershipNumber}'.",
                command.LastInsertedId.ToString(),
                null,
                JsonSerializer.Serialize(new
                {
                    Member.MembershipNumber,
                    Member.FirstName,
                    Member.MiddleName,
                    Member.LastName,
                    Member.ContactNumber,
                    Member.Email,
                    Member.Address,
                    Member.DateOfBirth,
                    Member.Sex,
                    Member.EmergencyContactName,
                    Member.EmergencyContactNumber,
                    Member.Remarks,
                    Member.MemberTypeId,
                    Member.DateJoined,
                    Member.MembershipStatus
                }));

            return RedirectToPage("/Members/Index");
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            MemberTypes = await LoadMemberTypesAsync();
            ErrorMessage = "That number was just used. Please reload the page for the next available number.";
            return Page();
        }
        catch (MySqlException)
        {
            MemberTypes = await LoadMemberTypesAsync();
            ErrorMessage =
                "The member could not be saved. Check your database connection.";
            return Page();
        }
    }

    private async Task<int> GetNextMembershipNumberAsync()
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Database connection is not configured.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        return await GetNextMembershipNumberAsync(connection);
    }

    private static async Task<int> GetNextMembershipNumberAsync(MySqlConnection connection)
    {
        await using var command = new MySqlCommand(
            "SELECT membership_number FROM members;", connection);
        await using var reader = await command.ExecuteReaderAsync();

        var usedNumbers = new HashSet<int>();
        while (await reader.ReadAsync())
        {
            if (reader[0] != DBNull.Value &&
                int.TryParse(reader.GetString(0), out int number) && number >= 0)
                usedNumbers.Add(number);
        }

        int next = 1;
        while (usedNumbers.Contains(next))
            next++;

        return next;
    }

    private async Task<List<SelectListItem>> LoadMemberTypesAsync()
    {
        var items = new List<SelectListItem>();
        string connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Database connection is not configured.");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        const string sql = "SELECT member_type_id, type_name FROM member_types WHERE is_active=1 ORDER BY type_name;";
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            items.Add(new SelectListItem(reader.GetString("type_name"), reader.GetInt32("member_type_id").ToString()));
        return items;
    }
}
