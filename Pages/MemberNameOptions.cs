using Microsoft.AspNetCore.Mvc.Rendering;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages;

public static class MemberNameOptions
{
    public static async Task<List<SelectListItem>> LoadAsync(
        IConfiguration configuration,
        string? currentName = null)
    {
        var connectionString =
            configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'DefaultConnection' was not found.");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT DISTINCT
                TRIM(CONCAT_WS(
                    ' ',
                    first_name,
                    NULLIF(TRIM(middle_name), ''),
                    last_name)) AS member_name
            FROM members
            WHERE membership_status = 'Active'
            ORDER BY member_name;
            """;

        var options = new List<SelectListItem>();
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var name = reader.GetString("member_name");
            options.Add(new SelectListItem(name, name));
        }

        var trimmedCurrentName = currentName?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedCurrentName) &&
            !options.Any(option => string.Equals(
                option.Value,
                trimmedCurrentName,
                StringComparison.OrdinalIgnoreCase)))
        {
            options.Add(new SelectListItem(
                trimmedCurrentName,
                trimmedCurrentName));
        }

        return options;
    }
}
