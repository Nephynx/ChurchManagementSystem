
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Services;
using System.Text.Json;

namespace ChurchOrganizationSystem.Pages.Contributions;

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
    public int ContributionId { get; set; }

    public string ReceiptNumber { get; set; } = "";

    [BindProperty]
    public int MemberId { get; set; }

    [BindProperty]
    public int ContributionTypeId { get; set; }

    [BindProperty]
    public decimal Amount { get; set; }

    [BindProperty]
    public DateTime ContributionDate { get; set; }

    [BindProperty]
    public string PaymentMethod { get; set; } = "Cash";

    [BindProperty]
    public string? Notes { get; set; }

    [BindProperty]
    public string? ReceivedBy { get; set; }

    public List<SelectListItem> Members { get; set; } = new();
    public List<SelectListItem> ContributionTypes { get; set; } = new();

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        await LoadDropdownsAsync(connection);

        const string sql = @"
            SELECT *
            FROM contributions
            WHERE contribution_id = @id";

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        ContributionId = reader.GetInt32("contribution_id");
        ReceiptNumber = reader.GetString("receipt_number");
        MemberId = reader.GetInt32("member_id");
        ContributionTypeId = reader.GetInt32("contribution_type_id");
        Amount = reader.GetDecimal("amount");
        ContributionDate = reader.GetDateTime("contribution_date");
        PaymentMethod = reader.GetString("payment_method");
        Notes = reader.IsDBNull(reader.GetOrdinal("notes"))
            ? null : reader.GetString("notes");
        ReceivedBy = reader.IsDBNull(reader.GetOrdinal("received_by"))
            ? null : reader.GetString("received_by");

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!new[] { "Cash", "Bank Transfer", "Check", "E-Wallet", "GCash", "Other" }
            .Contains(PaymentMethod))
            ModelState.AddModelError(nameof(PaymentMethod), "Choose a valid payment method.");

        if (Amount <= 0)
            ModelState.AddModelError(nameof(Amount),
                "Amount must be greater than zero.");

        if (MemberId <= 0)
            ModelState.AddModelError(nameof(MemberId),
                "Please select a member.");

        if (ContributionTypeId <= 0)
            ModelState.AddModelError(nameof(ContributionTypeId),
                "Please select a contribution type.");
        if (ContributionDate.Date > DateTime.Today)
            ModelState.AddModelError(nameof(ContributionDate), "Contribution date cannot be in the future.");

        if (!ModelState.IsValid)
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();
            await LoadDropdownsAsync(connection);
            await LoadReceiptNumberAsync(connection);
            return Page();
        }

        await using var db = new MySqlConnection(ConnectionString);
        await db.OpenAsync();

        const string snapshotSql = """
            SELECT receipt_number, member_id, contribution_type_id, amount,
                   contribution_date, payment_method, notes, received_by
            FROM contributions WHERE contribution_id = @id;
            """;
        object previousValue;
        await using (var snapshot = new MySqlCommand(snapshotSql, db))
        {
            snapshot.Parameters.AddWithValue("@id", ContributionId);
            await using var reader = await snapshot.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return NotFound();
            ReceiptNumber = reader.GetString("receipt_number");
            previousValue = new
            {
                ReceiptNumber,
                MemberId = reader.GetInt32("member_id"),
                ContributionTypeId = reader.GetInt32("contribution_type_id"),
                Amount = reader.GetDecimal("amount"),
                ContributionDate = reader.GetDateTime("contribution_date"),
                PaymentMethod = reader.GetString("payment_method"),
                Notes = reader.IsDBNull(reader.GetOrdinal("notes")) ? null : reader.GetString("notes"),
                ReceivedBy = reader.IsDBNull(reader.GetOrdinal("received_by")) ? null : reader.GetString("received_by")
            };
        }

        const string sql = @"
            UPDATE contributions
            SET member_id = @member,
                contribution_type_id = @type,
                amount = @amount,
                contribution_date = @date,
                payment_method = @payment,
                notes = @notes,
                received_by = @receivedBy
            WHERE contribution_id = @id";

        await using var command = new MySqlCommand(sql, db);

        command.Parameters.AddWithValue("@member", MemberId);
        command.Parameters.AddWithValue("@type", ContributionTypeId);
        command.Parameters.AddWithValue("@amount", Amount);
        command.Parameters.AddWithValue("@date", ContributionDate);
        command.Parameters.AddWithValue("@payment", PaymentMethod);
        command.Parameters.AddWithValue("@notes",
            string.IsNullOrWhiteSpace(Notes) ? DBNull.Value : Notes);
        command.Parameters.AddWithValue("@receivedBy",
            string.IsNullOrWhiteSpace(ReceivedBy) ? DBNull.Value : ReceivedBy);
        command.Parameters.AddWithValue("@id", ContributionId);

        await command.ExecuteNonQueryAsync();
        await _audit.WriteAsync(
            "Contributions",
            "Update",
            $"Updated contribution receipt '{ReceiptNumber}'.",
            ContributionId.ToString(),
            JsonSerializer.Serialize(previousValue),
            JsonSerializer.Serialize(new
            {
                ReceiptNumber,
                MemberId,
                ContributionTypeId,
                Amount,
                ContributionDate,
                PaymentMethod,
                Notes,
                ReceivedBy
            }));

        return RedirectToPage("./Index");
    }

    private async Task LoadDropdownsAsync(MySqlConnection connection)
    {
        Members.Clear();
        ContributionTypes.Clear();

        const string memberSql = @"
            SELECT member_id,
                   CONCAT(first_name, ' ', last_name) AS member_name
            FROM members
            WHERE membership_status = 'Active'
               OR member_id = @selectedMember
            ORDER BY first_name, last_name";

        await using (var command = new MySqlCommand(memberSql, connection))
        {
            command.Parameters.AddWithValue("@selectedMember", MemberId);

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                Members.Add(new SelectListItem
                {
                    Value = reader.GetInt32("member_id").ToString(),
                    Text = reader.GetString("member_name")
                });
            }
        }

        const string typeSql = @"
            SELECT contribution_type_id, type_name
            FROM contribution_types
            WHERE is_active = TRUE
               OR contribution_type_id = @selectedType
            ORDER BY type_name";

        await using (var command = new MySqlCommand(typeSql, connection))
        {
            command.Parameters.AddWithValue("@selectedType", ContributionTypeId);

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                ContributionTypes.Add(new SelectListItem
                {
                    Value = reader.GetInt32("contribution_type_id").ToString(),
                    Text = reader.GetString("type_name")
                });
            }
        }
    }

    private async Task LoadReceiptNumberAsync(MySqlConnection connection)
    {
        const string sql = @"
            SELECT receipt_number
            FROM contributions
            WHERE contribution_id = @id";

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", ContributionId);

        var result = await command.ExecuteScalarAsync();
        ReceiptNumber = result?.ToString() ?? "";
    }
}
