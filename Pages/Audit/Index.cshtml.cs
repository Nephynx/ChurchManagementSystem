using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Audit;

public class AuditLogRow
{
    public string? Username { get; set; }
    public string Module { get; set; } = "";
    public string Action { get; set; } = "";
    public string? Description { get; set; }
    public string? RecordId { get; set; }
    public string? PreviousValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime CreatedAt { get; set; }
}

[Authorize(Policy = "AdminOnly")]
public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;
    public IndexModel(IConfiguration configuration) => _configuration = configuration;
    public List<AuditLogRow> Logs { get; set; } = [];
    [BindProperty(SupportsGet = true)] public string Search { get; set; } = "";

    public async Task OnGetAsync()
    {
        var cs = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection was not found.");
        await using var connection = new MySqlConnection(cs);
        await connection.OpenAsync();

        const string sql = """
            SELECT u.username, a.module, a.action, a.description, a.record_id,
                   a.previous_value, a.new_value, a.created_at
            FROM audit_logs a
            LEFT JOIN users u ON u.user_id = a.user_id
            WHERE (@search = '' OR COALESCE(u.username, '') LIKE @pattern
                   OR a.module LIKE @pattern OR a.action LIKE @pattern
                   OR COALESCE(a.description, '') LIKE @pattern
                   OR COALESCE(a.record_id, '') LIKE @pattern)
            ORDER BY a.created_at DESC, a.log_id DESC
            LIMIT 500;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@search", Search.Trim());
        command.Parameters.AddWithValue("@pattern", $"%{Search.Trim()}%");
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            Logs.Add(new AuditLogRow
            {
                Username = reader.IsDBNull(reader.GetOrdinal("username")) ? null : reader.GetString("username"),
                Module = reader.GetString("module"),
                Action = reader.GetString("action"),
                Description = reader.IsDBNull(reader.GetOrdinal("description")) ? null : reader.GetString("description"),
                RecordId = reader.IsDBNull(reader.GetOrdinal("record_id")) ? null : reader.GetString("record_id"),
                PreviousValue = reader.IsDBNull(reader.GetOrdinal("previous_value")) ? null : reader.GetString("previous_value"),
                NewValue = reader.IsDBNull(reader.GetOrdinal("new_value")) ? null : reader.GetString("new_value"),
                CreatedAt = reader.GetDateTime("created_at")
            });
        }
    }
}
