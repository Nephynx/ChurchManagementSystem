using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Contributions;

public class ReceiptModel : PageModel
{
    private readonly IConfiguration _configuration;

    public ReceiptModel(IConfiguration configuration) => _configuration = configuration;

    public ReceiptDetails? Receipt { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        string connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection was not found.");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        const string sql = """
            SELECT c.receipt_number, c.contribution_date, c.amount,
                   c.payment_method, c.received_by, c.notes,
                   CONCAT_WS(' ', m.first_name, m.middle_name, m.last_name) AS member_name,
                   m.membership_number, ct.type_name
            FROM contributions c
            INNER JOIN members m ON m.member_id=c.member_id
            INNER JOIN contribution_types ct ON ct.contribution_type_id=c.contribution_type_id
            WHERE c.contribution_id=@id;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return NotFound();
        Receipt = new ReceiptDetails
        {
            ReceiptNumber = reader.GetString("receipt_number"),
            ContributionDate = reader.GetDateTime("contribution_date"),
            Amount = reader.GetDecimal("amount"),
            PaymentMethod = reader.GetString("payment_method"),
            ReceivedBy = reader.IsDBNull(reader.GetOrdinal("received_by")) ? null : reader.GetString("received_by"),
            Notes = reader.IsDBNull(reader.GetOrdinal("notes")) ? null : reader.GetString("notes"),
            MemberName = reader.GetString("member_name"),
            MembershipNumber = reader.GetString("membership_number"),
            ContributionType = reader.GetString("type_name")
        };
        return Page();
    }

    public class ReceiptDetails
    {
        public string ReceiptNumber { get; set; } = "";
        public DateTime ContributionDate { get; set; }
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = "";
        public string? ReceivedBy { get; set; }
        public string? Notes { get; set; }
        public string MemberName { get; set; } = "";
        public string MembershipNumber { get; set; } = "";
        public string ContributionType { get; set; } = "";
    }
}