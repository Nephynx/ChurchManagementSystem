using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.ContributionTypes;

public class EditModel : PageModel
{
    private readonly IConfiguration _configuration;

    public EditModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    [BindProperty]
    public int ContributionTypeId { get; set; }

    [BindProperty]
    public string TypeName { get; set; } = "";

    [BindProperty]
    public string? Description { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT contribution_type_id, type_name, description
            FROM contribution_types
            WHERE contribution_type_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        ContributionTypeId = reader.GetInt32("contribution_type_id");
        TypeName = reader.GetString("type_name");
        Description = reader["description"] as string;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        ContributionTypeId = id;
        TypeName = TypeName.Trim();
        Description = string.IsNullOrWhiteSpace(Description)
            ? null
            : Description.Trim();

        if (TypeName.Length is < 1 or > 100)
            ModelState.AddModelError(nameof(TypeName),
                "Enter a type name between 1 and 100 characters.");
        if (Description?.Length > 255)
            ModelState.AddModelError(nameof(Description),
                "Description cannot exceed 255 characters.");
        if (!ModelState.IsValid)
            return Page();

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            UPDATE contribution_types
            SET type_name = @name,
                description = @description
            WHERE contribution_type_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", TypeName);
        command.Parameters.AddWithValue("@description",
            (object?)Description ?? DBNull.Value);
        command.Parameters.AddWithValue("@id", id);

        try
        {
            if (await command.ExecuteNonQueryAsync() == 0)
                return NotFound();
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            ModelState.AddModelError(nameof(TypeName),
                "A contribution type with this name already exists.");
            return Page();
        }

        TempData["Message"] = "Contribution type updated successfully.";
        return RedirectToPage("/ContributionTypes/Index");
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "The database connection string is missing.");
}
