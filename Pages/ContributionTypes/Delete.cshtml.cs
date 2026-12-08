using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.ContributionTypes;

public class DeleteModel : PageModel
{
    private readonly IConfiguration _configuration;

    public DeleteModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public int ContributionTypeId { get; set; }
    public string TypeName { get; set; } = "";
    public string? Description { get; set; }
    public int ContributionCount { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        return await LoadAsync(id) ? Page() : NotFound();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using (var countCommand = new MySqlCommand(
            "SELECT COUNT(*) FROM contributions WHERE contribution_type_id = @id;",
            connection))
        {
            countCommand.Parameters.AddWithValue("@id", id);
            ContributionCount = Convert.ToInt32(
                await countCommand.ExecuteScalarAsync());
        }

        if (ContributionCount > 0)
        {
            TempData["Message"] =
                "This contribution type cannot be deleted because it is in use.";
            return RedirectToPage("/ContributionTypes/Index");
        }

        await using var deleteCommand = new MySqlCommand(
            "DELETE FROM contribution_types WHERE contribution_type_id = @id;",
            connection);
        deleteCommand.Parameters.AddWithValue("@id", id);

        if (await deleteCommand.ExecuteNonQueryAsync() == 0)
            return NotFound();

        TempData["Message"] = "Contribution type deleted successfully.";
        return RedirectToPage("/ContributionTypes/Index");
    }

    private async Task<bool> LoadAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT ct.contribution_type_id, ct.type_name, ct.description,
                   COUNT(c.contribution_id) AS contribution_count
            FROM contribution_types ct
            LEFT JOIN contributions c
                ON c.contribution_type_id = ct.contribution_type_id
            WHERE ct.contribution_type_id = @id
            GROUP BY ct.contribution_type_id, ct.type_name, ct.description;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return false;

        ContributionTypeId = reader.GetInt32("contribution_type_id");
        TypeName = reader.GetString("type_name");
        Description = reader["description"] as string;
        ContributionCount = Convert.ToInt32(reader["contribution_count"]);
        return true;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "The database connection string is missing.");
}
