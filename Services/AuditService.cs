using System.Security.Claims;
using System.Text.Json;
using MySqlConnector;

namespace ChurchOrganizationSystem.Services;

public class AuditService
{
    public const string AuditWrittenItemKey = "DetailedAuditWritten";

    private readonly IConfiguration _configuration;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AuditService(IConfiguration configuration, IHttpContextAccessor httpContextAccessor)
    {
        _configuration = configuration;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task WriteAsync(
        string module,
        string action,
        string description,
        string? recordId = null,
        string? previousValue = null,
        string? newValue = null)
    {
        var connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection was not found.");

        var user = _httpContextAccessor.HttpContext?.User;
        var userIdText = user?.FindFirstValue(ClaimTypes.NameIdentifier);
        int? userId = int.TryParse(userIdText, out var parsed) ? parsed : null;

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            INSERT INTO audit_logs
                (user_id, module, action, description, record_id,
                 previous_value, new_value, created_at)
            VALUES
                (@userId, @module, @action, @description, @recordId,
                 @previousValue, @newValue, CURRENT_TIMESTAMP);
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@userId", (object?)userId ?? DBNull.Value);
        command.Parameters.AddWithValue("@module", module);
        command.Parameters.AddWithValue("@action", action);
        command.Parameters.AddWithValue("@description", description);
        command.Parameters.AddWithValue("@recordId", (object?)recordId ?? DBNull.Value);
        command.Parameters.AddWithValue("@previousValue", (object?)previousValue ?? DBNull.Value);
        command.Parameters.AddWithValue("@newValue", (object?)newValue ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();

        if (_httpContextAccessor.HttpContext is { } context)
            context.Items[AuditWrittenItemKey] = true;
    }

    public Task WriteChangeAsync(
        string module,
        string action,
        string description,
        string? recordId,
        object? previousValue,
        object? newValue)
    {
        return WriteAsync(
            module,
            action,
            description,
            recordId,
            SerializeSnapshot(previousValue),
            SerializeSnapshot(newValue));
    }

    private static string? SerializeSnapshot(object? value) =>
        value is null ? null : JsonSerializer.Serialize(value);
}
