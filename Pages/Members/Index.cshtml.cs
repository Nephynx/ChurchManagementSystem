
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Members;
public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<IndexModel> _logger;

    public IndexModel(IConfiguration configuration, ILogger<IndexModel> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public List<MemberRow> Members { get; set; } = new();
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)]
    public string? SearchTerm { get; set; } = "";
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)]
    public string? StatusFilter { get; set; } = "";
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        try
        {
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "The database connection string is missing.");

            await using var connection =
                new MySqlConnection(connectionString);

            await connection.OpenAsync();

            var search = (SearchTerm ?? "").Trim();
            var status = (StatusFilter ?? "").Trim();

            const string sql = """
                  SELECT m.member_id, m.membership_number,
                       first_name, middle_name, last_name,
                       contact_number, email, address,
                      date_joined, membership_status, mt.type_name AS member_type_name
                  FROM members m
                  LEFT JOIN member_types mt ON mt.member_type_id = m.member_type_id
                  WHERE (@search = '' OR m.membership_number LIKE @pattern
                     OR m.contact_number LIKE @pattern
                     OR m.middle_name LIKE @pattern
                     OR CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) LIKE @pattern)
                    AND (@status = '' OR m.membership_status = @status)
                  ORDER BY membership_number, member_id;
                """;

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@search", search);
            command.Parameters.AddWithValue("@pattern", $"%{search}%");
            command.Parameters.AddWithValue("@status", status);

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                Members.Add(new MemberRow
                {
                    MemberId = reader.GetInt32("member_id"),
                    MembershipNumber = reader.GetString("membership_number"),
                    MemberTypeName = reader.IsDBNull(reader.GetOrdinal("member_type_name"))
                        ? null : reader.GetString("member_type_name"),
                    FirstName = reader.GetString("first_name"),
                    MiddleName = reader["middle_name"] as string,
                    LastName = reader.GetString("last_name"),
                    ContactNumber = reader["contact_number"] as string,
                    Email = reader["email"] as string,
                    Address = reader["address"] as string,
                    DateJoined = reader.GetDateTime("date_joined"),
                    MembershipStatus = reader.GetString("membership_status")
                });
            }
        }
        catch (MySqlException exception)
        {
            _logger.LogError(exception, "Failed to load members from MySQL.");
            ErrorMessage =
                "Could not load members from MySQL. Check the server, connection settings, and database.";
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError(exception, "Member loading is not configured correctly.");
            ErrorMessage = "Could not load members because the database connection is not configured.";
        }
    }
}
