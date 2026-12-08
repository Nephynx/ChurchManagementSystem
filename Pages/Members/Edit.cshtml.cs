
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Pages;
using ChurchOrganizationSystem.Services;
using System.Text.Json;

namespace ChurchOrganizationSystem.Pages.Members;

public class EditModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public EditModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    [BindProperty]
    public MemberEditInput Input { get; set; } = new();

    public string? ErrorMessage { get; set; }
    public List<SelectListItem> MemberTypes { get; set; } = [];

    public async Task<IActionResult> OnGetAsync(int id)
    {
        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        const string sql = """
                 SELECT member_id, membership_number, member_type_id,
                   first_name, middle_name, last_name,
                   contact_number, email, address,
                     date_of_birth, sex, emergency_contact_name,
                     emergency_contact_number, remarks,
                   date_joined, membership_status
            FROM members
            WHERE member_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return NotFound();
        }

        Input = new MemberEditInput
        {
            MemberId = reader.GetInt32("member_id"),
            MembershipNumber = reader.GetString("membership_number"),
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
            MembershipStatus = reader.GetString("membership_status")
        };

        MemberTypes = await LoadMemberTypesAsync();

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        Input.MemberId = id;

        if (Input.DateOfBirth.HasValue && Input.DateOfBirth.Value.Date > DateTime.Today)
            ModelState.AddModelError("Input.DateOfBirth", "Date of birth cannot be in the future.");
        if (Input.DateJoined.Date > DateTime.Today)
            ModelState.AddModelError("Input.DateJoined", "Date joined cannot be in the future.");

        if (Input.MembershipStatus != "Active" &&
            Input.MembershipStatus != "Inactive")
        {
            ModelState.AddModelError(
                "Input.MembershipStatus",
                "Please select a valid membership status.");
        }

        if (!ModelState.IsValid)
        {
            MemberTypes = await LoadMemberTypesAsync();
            return Page();
        }

        string connectionString =
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "The database connection string is missing.");

        try
        {
            await using var connection =
                new MySqlConnection(connectionString);

            await connection.OpenAsync();

            const string snapshotSql = """
                SELECT membership_number, first_name, middle_name, last_name,
                       contact_number, email, address, date_of_birth, sex,
                       emergency_contact_name, emergency_contact_number,
                       remarks, member_type_id, date_joined, membership_status
                FROM members WHERE member_id = @id;
                """;
            object previousValue;
            await using (var snapshot = new MySqlCommand(snapshotSql, connection))
            {
                snapshot.Parameters.AddWithValue("@id", id);
                await using var reader = await snapshot.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return NotFound();
                previousValue = new
                {
                    MembershipNumber = ReadNullableValue(reader, "membership_number"),
                    FirstName = ReadNullableValue(reader, "first_name"),
                    MiddleName = ReadNullableValue(reader, "middle_name"),
                    LastName = ReadNullableValue(reader, "last_name"),
                    ContactNumber = ReadNullableValue(reader, "contact_number"),
                    Email = ReadNullableValue(reader, "email"),
                    Address = ReadNullableValue(reader, "address"),
                    DateOfBirth = ReadNullableValue(reader, "date_of_birth"),
                    Sex = ReadNullableValue(reader, "sex"),
                    EmergencyContactName = ReadNullableValue(reader, "emergency_contact_name"),
                    EmergencyContactNumber = ReadNullableValue(reader, "emergency_contact_number"),
                    Remarks = ReadNullableValue(reader, "remarks"),
                    MemberTypeId = ReadNullableValue(reader, "member_type_id"),
                    DateJoined = ReadNullableValue(reader, "date_joined"),
                    MembershipStatus = ReadNullableValue(reader, "membership_status")
                };
            }

            const string sql = """
                UPDATE members
                SET membership_number = @membershipNumber,
                    first_name = @firstName,
                    middle_name = @middleName,
                    last_name = @lastName,
                    contact_number = @contactNumber,
                    email = @email,
                    address = @address,
                    date_of_birth = @dateOfBirth,
                    sex = @sex,
                    emergency_contact_name = @emergencyContactName,
                    emergency_contact_number = @emergencyContactNumber,
                    remarks = @remarks,
                    member_type_id = @memberTypeId,
                    date_joined = @dateJoined,
                    membership_status = @membershipStatus
                WHERE member_id = @id;
                """;

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue(
                "@membershipNumber", Input.MembershipNumber.Trim());
            command.Parameters.AddWithValue(
                "@firstName", Input.FirstName.Trim());
            command.Parameters.AddWithValue(
                "@middleName",
                string.IsNullOrWhiteSpace(Input.MiddleName)
                    ? DBNull.Value : Input.MiddleName.Trim());
            command.Parameters.AddWithValue(
                "@lastName", Input.LastName.Trim());
            command.Parameters.AddWithValue(
                "@contactNumber",
                string.IsNullOrWhiteSpace(Input.ContactNumber)
                    ? DBNull.Value : Input.ContactNumber.Trim());
            command.Parameters.AddWithValue(
                "@email",
                string.IsNullOrWhiteSpace(Input.Email)
                    ? DBNull.Value : Input.Email.Trim());
            command.Parameters.AddWithValue(
                "@address",
                string.IsNullOrWhiteSpace(Input.Address)
                    ? DBNull.Value : Input.Address.Trim());
            command.Parameters.AddWithValue("@dateOfBirth",
                (object?)Input.DateOfBirth?.Date ?? DBNull.Value);
            command.Parameters.AddWithValue("@sex", (object?)Input.Sex ?? DBNull.Value);
            command.Parameters.AddWithValue("@emergencyContactName",
                (object?)Input.EmergencyContactName?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@emergencyContactNumber",
                (object?)Input.EmergencyContactNumber?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@remarks",
                (object?)Input.Remarks?.Trim() ?? DBNull.Value);
            command.Parameters.AddWithValue("@memberTypeId",
                (object?)Input.MemberTypeId ?? DBNull.Value);
            command.Parameters.AddWithValue(
                "@dateJoined", Input.DateJoined.Date);
            command.Parameters.AddWithValue(
                "@membershipStatus", Input.MembershipStatus);
            command.Parameters.AddWithValue("@id", id);

            int rowsAffected = await command.ExecuteNonQueryAsync();

            if (rowsAffected == 0)
            {
                await using var checkCommand = new MySqlCommand(
                    "SELECT COUNT(*) FROM members WHERE member_id = @id;",
                    connection);

                checkCommand.Parameters.AddWithValue("@id", id);

                long exists = Convert.ToInt64(
                    await checkCommand.ExecuteScalarAsync());

                if (exists == 0)
                {
                    return NotFound();
                }
            }

            await _audit.WriteAsync(
                "Members",
                "Update",
                $"Updated member '{Input.MembershipNumber}'.",
                id.ToString(),
                JsonSerializer.Serialize(previousValue),
                JsonSerializer.Serialize(new
                {
                    Input.MembershipNumber,
                    Input.FirstName,
                    Input.MiddleName,
                    Input.LastName,
                    Input.ContactNumber,
                    Input.Email,
                    Input.Address,
                    Input.DateOfBirth,
                    Input.Sex,
                    Input.EmergencyContactName,
                    Input.EmergencyContactNumber,
                    Input.Remarks,
                    Input.MemberTypeId,
                    Input.DateJoined,
                    Input.MembershipStatus
                }));

            return RedirectToPage(
                "/Members/Details", new { id });
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            MemberTypes = await LoadMemberTypesAsync();
            ModelState.AddModelError(
                "Input.MembershipNumber",
                "That membership number is already in use.");

            return Page();
        }
        catch (MySqlException)
        {
            MemberTypes = await LoadMemberTypesAsync();
            ErrorMessage =
                "Could not update the member. Please check your database connection and try again.";

            return Page();
        }
    }

    private async Task<List<SelectListItem>> LoadMemberTypesAsync()
    {
        var items = new List<SelectListItem>();
        string connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("The database connection string is missing.");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        const string sql = "SELECT member_type_id, type_name FROM member_types WHERE is_active=1 ORDER BY type_name;";
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            items.Add(new SelectListItem(reader.GetString("type_name"), reader.GetInt32("member_type_id").ToString()));
        return items;
    }

    private static object? ReadNullableValue(MySqlDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal);
    }
}

public class MemberEditInput
{
    public int MemberId { get; set; }

    [Required]
    [StringLength(20)]
    [Display(Name = "Membership Number")]
    public string MembershipNumber { get; set; } = "";

    public int? MemberTypeId { get; set; }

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

    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(150)]
    public string? Email { get; set; }

    [StringLength(255)]
    public string? Address { get; set; }

    [DataType(DataType.Date)] public DateTime? DateOfBirth { get; set; }
    [StringLength(30)] public string? Sex { get; set; }
    [StringLength(150)] public string? EmergencyContactName { get; set; }
    [StringLength(30)]
    [PhoneNumber(ErrorMessage = "Enter a valid emergency contact number containing 7-15 digits.")]
    public string? EmergencyContactNumber { get; set; }
    [StringLength(2000)] public string? Remarks { get; set; }

    [Required]
    [DataType(DataType.Date)]
    [Display(Name = "Date Joined")]
    public DateTime DateJoined { get; set; }

    [Required]
    [Display(Name = "Membership Status")]
    public string MembershipStatus { get; set; } = "Active";
}
