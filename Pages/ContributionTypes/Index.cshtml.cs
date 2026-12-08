using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.ContributionTypes;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    [BindProperty(Name = "view", SupportsGet = true)]
    public string ViewMode { get; set; } = "view";

    public IndexModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public List<TypeRow> Types { get; set; } = new();

    [BindProperty]
    public string TypeName { get; set; } = "";

    [BindProperty]
    public string? Description { get; set; }

    public string? Message { get; set; }

    public async Task OnGetAsync()
    {
        await LoadTypesAsync();
    }

    public async Task<IActionResult> OnPostAddAsync()
    {
        TypeName = TypeName.Trim();

        if (string.IsNullOrWhiteSpace(TypeName))
        {
            ModelState.AddModelError(nameof(TypeName),
                "Please enter a contribution type name.");
            await LoadTypesAsync();
            return Page();
        }

        if (TypeName.Length > 100)
        {
            ModelState.AddModelError(nameof(TypeName),
                "The name cannot exceed 100 characters.");
            await LoadTypesAsync();
            return Page();
        }

        try
        {
            await using var connection = new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));

            await connection.OpenAsync();

            const string sql = """
                INSERT INTO contribution_types
                    (type_name, description, is_active)
                VALUES
                    (@name, @description, TRUE);
                """;

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@name", TypeName);
            command.Parameters.AddWithValue(
                "@description",
                string.IsNullOrWhiteSpace(Description)
                    ? DBNull.Value
                    : Description.Trim());

            await command.ExecuteNonQueryAsync();
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            ModelState.AddModelError(nameof(TypeName),
                "This contribution type already exists.");
            await LoadTypesAsync();
            return Page();
        }

        TempData["Message"] = "Contribution type added successfully.";
        return RedirectToPage(new { view = "add" });
    }

    public async Task<IActionResult> OnPostToggleAsync(int id)
    {
        await using var connection = new MySqlConnection(
            _configuration.GetConnectionString("DefaultConnection"));

        await connection.OpenAsync();

        const string sql = """
            UPDATE contribution_types
            SET is_active = NOT is_active
            WHERE contribution_type_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync();

        TempData["Message"] = "Contribution type status updated.";
        return RedirectToPage();
    }

    private async Task LoadTypesAsync()
    {
        Types.Clear();

        await using var connection = new MySqlConnection(
            _configuration.GetConnectionString("DefaultConnection"));

        await connection.OpenAsync();

        const string sql = """
            SELECT contribution_type_id, type_name,
                   description, is_active
            FROM contribution_types
            ORDER BY type_name;
            """;

        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            Types.Add(new TypeRow
            {
                Id = reader.GetInt32("contribution_type_id"),
                Name = reader.GetString("type_name"),
                Description = reader.IsDBNull(
                    reader.GetOrdinal("description"))
                    ? ""
                    : reader.GetString("description"),
                IsActive = reader.GetBoolean("is_active")
            });
        }
    }

    public class TypeRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public bool IsActive { get; set; }
    }
}