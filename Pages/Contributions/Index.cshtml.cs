
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;
using ChurchOrganizationSystem.Services;
using System.Text.Json;

namespace ChurchOrganizationSystem.Pages.Contributions;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public IndexModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    [BindProperty(SupportsGet = true)]
    public string? SearchTerm { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? SelectedType { get; set; }

    [BindProperty(SupportsGet = true)]
    public string PaymentMethod { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public DateTime? StartDate { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? EndDate { get; set; }

    [BindProperty(SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public int TotalRecords { get; set; }

    public int TotalPages =>
        (int)Math.Ceiling((double)TotalRecords / PageSize);

    public List<SelectListItem> ContributionTypes { get; set; } = new();

    public List<ContributionRow> Contributions { get; set; } = new();

    public decimal FilteredTotal { get; private set; }

    public class ContributionRow
    {
        public int ContributionId { get; set; }
        public string ReceiptNumber { get; set; } = "";
        public string MemberName { get; set; } = "";
        public string TypeName { get; set; } = "";
        public decimal Amount { get; set; }
        public DateTime ContributionDate { get; set; }
        public string PaymentMethod { get; set; } = "";
    }

    public async Task OnGetAsync()
    {
        await using var connection = new MySqlConnection(
            _configuration.GetConnectionString("DefaultConnection"));

        await connection.OpenAsync();

        const string typeSql = @"
            SELECT contribution_type_id, type_name
            FROM contribution_types
            ORDER BY type_name";

        await using (var typeCommand = new MySqlCommand(typeSql, connection))
        await using (var typeReader = await typeCommand.ExecuteReaderAsync())
        {
            while (await typeReader.ReadAsync())
            {
                ContributionTypes.Add(new SelectListItem
                {
                    Value = typeReader.GetInt32("contribution_type_id").ToString(),
                    Text = typeReader.GetString("type_name")
                });
            }
        }

        string countSql = @"
            SELECT COUNT(*)
            FROM contributions c
            INNER JOIN members m ON c.member_id = m.member_id
            WHERE
                (@search = ''
                    OR c.receipt_number LIKE @keyword
                    OR m.first_name LIKE @keyword
                    OR m.last_name LIKE @keyword
                    OR CONCAT(m.first_name, ' ', m.last_name) LIKE @keyword)
                AND (@type IS NULL OR c.contribution_type_id = @type)
                AND (@paymentMethod = '' OR c.payment_method = @paymentMethod)
                AND (@startDate IS NULL OR c.contribution_date >= @startDate)
                AND (@endDate IS NULL OR c.contribution_date < DATE_ADD(@endDate, INTERVAL 1 DAY))";

        await using (var countCommand = new MySqlCommand(countSql, connection))
        {
            AddFilterParameters(countCommand);

            TotalRecords = Convert.ToInt32(
                await countCommand.ExecuteScalarAsync());
        }

        const string totalSql = @"
            SELECT COALESCE(SUM(c.amount), 0)
            FROM contributions c
            INNER JOIN members m ON c.member_id = m.member_id
            WHERE
                (@search = ''
                    OR c.receipt_number LIKE @keyword
                    OR m.first_name LIKE @keyword
                    OR m.last_name LIKE @keyword
                    OR CONCAT(m.first_name, ' ', m.last_name) LIKE @keyword)
                AND (@type IS NULL OR c.contribution_type_id = @type)
                AND (@paymentMethod = '' OR c.payment_method = @paymentMethod)
                AND (@startDate IS NULL OR c.contribution_date >= @startDate)
                AND (@endDate IS NULL OR c.contribution_date < DATE_ADD(@endDate, INTERVAL 1 DAY))";

        await using (var totalCommand = new MySqlCommand(totalSql, connection))
        {
            AddFilterParameters(totalCommand);
            FilteredTotal = Convert.ToDecimal(
                await totalCommand.ExecuteScalarAsync());
        }

        PageNumber = Math.Max(1, PageNumber);

        string sql = @"
            SELECT
                c.contribution_id,
                c.receipt_number,
                CONCAT(m.first_name, ' ',
                    IFNULL(CONCAT(m.middle_name, ' '), ''),
                    m.last_name) AS member_name,
                ct.type_name,
                c.amount,
                c.contribution_date,
                c.payment_method
            FROM contributions c
            INNER JOIN members m
                ON c.member_id = m.member_id
            INNER JOIN contribution_types ct
                ON c.contribution_type_id = ct.contribution_type_id
            WHERE
                (@search = ''
                    OR c.receipt_number LIKE @keyword
                    OR m.first_name LIKE @keyword
                    OR m.last_name LIKE @keyword
                    OR CONCAT(m.first_name, ' ', m.last_name) LIKE @keyword)
                AND (@type IS NULL OR c.contribution_type_id = @type)
                AND (@paymentMethod = '' OR c.payment_method = @paymentMethod)
                AND (@startDate IS NULL OR c.contribution_date >= @startDate)
                AND (@endDate IS NULL OR c.contribution_date < DATE_ADD(@endDate, INTERVAL 1 DAY))
            ORDER BY c.contribution_date DESC
            LIMIT @pageSize OFFSET @offset";

        await using var command = new MySqlCommand(sql, connection);

        AddFilterParameters(command);
        command.Parameters.AddWithValue("@pageSize", PageSize);
        command.Parameters.AddWithValue("@offset",
            (long)(PageNumber - 1) * PageSize);

        await using var contributionReader = await command.ExecuteReaderAsync();

        while (await contributionReader.ReadAsync())
        {
            Contributions.Add(new ContributionRow
            {
                ContributionId = contributionReader.GetInt32("contribution_id"),
                ReceiptNumber = contributionReader.GetString("receipt_number"),
                MemberName = contributionReader.GetString("member_name"),
                TypeName = contributionReader.GetString("type_name"),
                Amount = contributionReader.GetDecimal("amount"),
                ContributionDate = contributionReader.GetDateTime("contribution_date"),
                PaymentMethod = contributionReader.GetString("payment_method")
            });
        }
    }

    private void AddFilterParameters(MySqlCommand command)
    {
        string search = SearchTerm?.Trim() ?? "";

        command.Parameters.AddWithValue("@search", search);
        command.Parameters.AddWithValue("@keyword", $"%{search}%");
        command.Parameters.AddWithValue("@type",
            SelectedType.HasValue ? SelectedType.Value : DBNull.Value);
        command.Parameters.AddWithValue("@paymentMethod", PaymentMethod);
        command.Parameters.AddWithValue("@startDate",
            StartDate.HasValue ? StartDate.Value.Date : DBNull.Value);
        command.Parameters.AddWithValue("@endDate",
            EndDate.HasValue ? EndDate.Value.Date : DBNull.Value);
    }

    public async Task<IActionResult> OnGetExportCsvAsync()
    {
        await using var connection = new MySqlConnection(
            _configuration.GetConnectionString("DefaultConnection"));

        await connection.OpenAsync();

        string sql = @"
            SELECT
                c.receipt_number,
                CONCAT(m.first_name, ' ',
                    IFNULL(CONCAT(m.middle_name, ' '), ''),
                    m.last_name) AS member_name,
                ct.type_name,
                c.amount,
                c.contribution_date,
                c.payment_method,
                c.received_by,
                c.notes
            FROM contributions c
            INNER JOIN members m
                ON c.member_id = m.member_id
            INNER JOIN contribution_types ct
                ON c.contribution_type_id = ct.contribution_type_id
            WHERE
                (@search = ''
                    OR c.receipt_number LIKE @keyword
                    OR m.first_name LIKE @keyword
                    OR m.last_name LIKE @keyword
                    OR CONCAT(m.first_name, ' ', m.last_name) LIKE @keyword)
                AND (@type IS NULL OR c.contribution_type_id = @type)
                AND (@paymentMethod = '' OR c.payment_method = @paymentMethod)
                AND (@startDate IS NULL OR c.contribution_date >= @startDate)
                AND (@endDate IS NULL OR c.contribution_date < DATE_ADD(@endDate, INTERVAL 1 DAY))
            ORDER BY c.contribution_date DESC";

        await using var command = new MySqlCommand(sql, connection);

        AddFilterParameters(command);

        await using var reader = await command.ExecuteReaderAsync();

        var csv = new StringBuilder();

        csv.AppendLine(
            "Receipt Number,Member,Contribution Type,Amount,Date,Payment Method,Received By,Notes");

        while (await reader.ReadAsync())
        {
            string[] values =
            {
                reader.GetString("receipt_number"),
                reader.GetString("member_name"),
                reader.GetString("type_name"),
                reader.GetDecimal("amount").ToString("0.00"),
                reader.GetDateTime("contribution_date").ToString("yyyy-MM-dd HH:mm:ss"),
                reader.GetString("payment_method"),
                reader.IsDBNull(reader.GetOrdinal("received_by"))
                    ? "" : reader.GetString("received_by"),
                reader.IsDBNull(reader.GetOrdinal("notes"))
                    ? "" : reader.GetString("notes")
            };

            csv.AppendLine(string.Join(",", values.Select(FormatCsvField)));
        }

        byte[] fileBytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv.ToString()))
            .ToArray();

        return File(
            fileBytes,
            "text/csv; charset=utf-8",
            $"Contributions_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
    }

    private static string FormatCsvField(string value)
    {
        string trimmedValue = value.TrimStart();
        if (value.Length > 0 &&
            (value[0] == '\t' || value[0] == '\r' ||
             (trimmedValue.Length > 0 && "=+-@".Contains(trimmedValue[0]))))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await using var connection = new MySqlConnection(
            _configuration.GetConnectionString("DefaultConnection"));

        await connection.OpenAsync();

        const string snapshotSql = """
            SELECT receipt_number, member_id, contribution_type_id, amount,
                   contribution_date, payment_method, notes, received_by
            FROM contributions WHERE contribution_id = @id;
            """;
        object snapshotValue;
        string receiptNumber;
        await using (var snapshot = new MySqlCommand(snapshotSql, connection))
        {
            snapshot.Parameters.AddWithValue("@id", id);
            await using var reader = await snapshot.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return NotFound();
            receiptNumber = reader.GetString("receipt_number");
            snapshotValue = new
            {
                ReceiptNumber = receiptNumber,
                MemberId = reader.GetInt32("member_id"),
                ContributionTypeId = reader.GetInt32("contribution_type_id"),
                Amount = reader.GetDecimal("amount"),
                ContributionDate = reader.GetDateTime("contribution_date"),
                PaymentMethod = reader.GetString("payment_method"),
                Notes = reader.IsDBNull(reader.GetOrdinal("notes")) ? null : reader.GetString("notes"),
                ReceivedBy = reader.IsDBNull(reader.GetOrdinal("received_by")) ? null : reader.GetString("received_by")
            };
        }

        const string sql = "DELETE FROM contributions WHERE contribution_id = @id";
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        if (await command.ExecuteNonQueryAsync() != 1)
            return NotFound();

        await _audit.WriteAsync(
            "Contributions",
            "Delete",
            $"Deleted contribution receipt '{receiptNumber}'.",
            id.ToString(),
            JsonSerializer.Serialize(snapshotValue),
            null);

        return RedirectToPage("./Index");
    }
}
