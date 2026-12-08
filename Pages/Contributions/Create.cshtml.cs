
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Services;
using System.Text.Json;

namespace ChurchOrganizationSystem.Pages.Contributions;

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
    public int MemberId { get; set; }

    [BindProperty]
    public int ContributionTypeId { get; set; }

    [BindProperty]
    public decimal Amount { get; set; }

    [BindProperty]
    public DateTime ContributionDate { get; set; } = DateTime.Now;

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

    public async Task OnGetAsync()
    {
        await LoadDropdownsAsync();
    }

    private async Task LoadDropdownsAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        string memberSql = @"
            SELECT member_id,
                   CONCAT(first_name, ' ', last_name) AS member_name
            FROM members
            WHERE membership_status = 'Active'
            ORDER BY first_name, last_name";

        await using (var command = new MySqlCommand(memberSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                Members.Add(new SelectListItem
                {
                    Value = reader.GetInt32("member_id").ToString(),
                    Text = reader.GetString("member_name")
                });
            }
        }

        string typeSql = @"
            SELECT contribution_type_id, type_name
            FROM contribution_types
            WHERE is_active = TRUE
            ORDER BY type_name";

        await using (var command = new MySqlCommand(typeSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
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

    public async Task<IActionResult> OnPostAsync()
    {
        if (!new[] { "Cash", "Bank Transfer", "Check", "E-Wallet", "GCash", "Other" }
            .Contains(PaymentMethod))
            ModelState.AddModelError(nameof(PaymentMethod), "Choose a valid payment method.");

        if (Amount <= 0)
        {
            ModelState.AddModelError(nameof(Amount),
                "Amount must be greater than zero.");
        }

        if (MemberId <= 0)
        {
            ModelState.AddModelError(nameof(MemberId),
                "Please select a member.");
        }

        if (ContributionTypeId <= 0)
        {
            ModelState.AddModelError(nameof(ContributionTypeId),
                "Please select a contribution type.");
        }
        if (ContributionDate.Date > DateTime.Today)
            ModelState.AddModelError(nameof(ContributionDate), "Contribution date cannot be in the future.");

        if (!ModelState.IsValid)
        {
            await LoadDropdownsAsync();
            return Page();
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string memberCheckSql = """
            SELECT COUNT(*) FROM members
            WHERE member_id = @memberId AND membership_status = 'Active';
            """;
        await using (var check = new MySqlCommand(memberCheckSql, connection))
        {
            check.Parameters.AddWithValue("@memberId", MemberId);
            if (Convert.ToInt32(await check.ExecuteScalarAsync()) == 0)
            {
                ModelState.AddModelError(nameof(MemberId), "Select an existing active member.");
                await LoadDropdownsAsync();
                return Page();
            }
        }

        const string typeCheckSql = """
            SELECT COUNT(*) FROM contribution_types
            WHERE contribution_type_id = @typeId AND is_active = TRUE;
            """;
        await using (var check = new MySqlCommand(typeCheckSql, connection))
        {
            check.Parameters.AddWithValue("@typeId", ContributionTypeId);
            if (Convert.ToInt32(await check.ExecuteScalarAsync()) == 0)
            {
                ModelState.AddModelError(nameof(ContributionTypeId), "Select an active contribution type.");
                await LoadDropdownsAsync();
                return Page();
            }
        }

        string receiptNumber =
            "CON-" + DateTime.Now.ToString("yyyyMMddHHmmss") +
            Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        string sql = @"
            INSERT INTO contributions
            (
                receipt_number,
                member_id,
                contribution_type_id,
                amount,
                contribution_date,
                payment_method,
                notes,
                received_by
            )
            VALUES
            (
                @receipt,
                @member,
                @type,
                @amount,
                @date,
                @payment,
                @notes,
                @receivedBy
            )";

        await using var command = new MySqlCommand(sql, connection);

        command.Parameters.AddWithValue("@receipt", receiptNumber);
        command.Parameters.AddWithValue("@member", MemberId);
        command.Parameters.AddWithValue("@type", ContributionTypeId);
        command.Parameters.AddWithValue("@amount", Amount);
        command.Parameters.AddWithValue("@date", ContributionDate);
        command.Parameters.AddWithValue("@payment", PaymentMethod);
        command.Parameters.AddWithValue("@notes",
            string.IsNullOrWhiteSpace(Notes) ? DBNull.Value : Notes);
        command.Parameters.AddWithValue("@receivedBy",
            string.IsNullOrWhiteSpace(ReceivedBy) ? DBNull.Value : ReceivedBy);

        await command.ExecuteNonQueryAsync();
        await _audit.WriteAsync(
            "Contributions",
            "Create",
            $"Recorded contribution receipt '{receiptNumber}'.",
            command.LastInsertedId.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                receiptNumber,
                MemberId,
                ContributionTypeId,
                Amount,
                ContributionDate,
                PaymentMethod,
                ReceivedBy,
                Notes
            }));

        return RedirectToPage("./Index");
    }
}
