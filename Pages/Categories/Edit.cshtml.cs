
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Categories;

public class EditModel : PageModel
{
    private readonly IConfiguration _configuration;

    public EditModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    [BindProperty]
    public int CategoryId { get; set; }

    [BindProperty]
    public string CategoryName { get; set; } = "";

    [BindProperty]
    public string? Description { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        string connectionString = GetConnectionString();

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT category_id, category_name, description
            FROM member_categories
            WHERE category_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        CategoryId = reader.GetInt32("category_id");
        CategoryName = reader.GetString("category_name");
        Description = reader["description"] as string;

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        CategoryId = id;
        CategoryName = (CategoryName ?? "").Trim();
        Description = string.IsNullOrWhiteSpace(Description)
            ? null
            : Description.Trim();

        if (CategoryName.Length == 0 || CategoryName.Length > 100)
            ModelState.AddModelError(nameof(CategoryName),
                "Enter a category name between 1 and 100 characters.");

        if (Description?.Length > 255)
            ModelState.AddModelError(nameof(Description),
                "Description cannot exceed 255 characters.");

        if (!ModelState.IsValid)
            return Page();

        string connectionString = GetConnectionString();

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            UPDATE member_categories
            SET category_name = @name,
                description = @description
            WHERE category_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", CategoryName);
        command.Parameters.AddWithValue(
            "@description", (object?)Description ?? DBNull.Value);
        command.Parameters.AddWithValue("@id", id);

        try
        {
            await command.ExecuteNonQueryAsync();

            TempData["CategoryMessage"] =
                "Category updated successfully.";

            return RedirectToPage("/Categories/Index",
                new { view = "view", categoryId = id });
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            ModelState.AddModelError(nameof(CategoryName),
                "A category with this name already exists.");
            return Page();
        }
    }

    private string GetConnectionString() =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "The database connection string is missing.");
}
