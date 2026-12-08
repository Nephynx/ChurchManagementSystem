
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Categories;

public class DeleteModel : PageModel
{
    private readonly IConfiguration _configuration;

    public DeleteModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string? Description { get; set; }
    public int AssignedMemberCount { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        string connectionString = GetConnectionString();

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            SELECT c.category_id, c.category_name, c.description,
                   COUNT(a.member_id) AS assigned_count
            FROM member_categories AS c
            LEFT JOIN member_category_assignments AS a
                ON a.category_id = c.category_id
            WHERE c.category_id = @id
            GROUP BY c.category_id, c.category_name, c.description;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        CategoryId = reader.GetInt32("category_id");
        CategoryName = reader.GetString("category_name");
        Description = reader["description"] as string;
        AssignedMemberCount = Convert.ToInt32(reader["assigned_count"]);

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        string connectionString = GetConnectionString();

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string sql = """
            DELETE FROM member_categories
            WHERE category_id = @id;
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        int affectedRows = await command.ExecuteNonQueryAsync();

        if (affectedRows == 0)
            return NotFound();

        TempData["CategoryMessage"] =
            "Category deleted successfully. Its member assignments were also removed.";

        return RedirectToPage("/Categories/Index", new { view = "view" });
    }

    private string GetConnectionString() =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "The database connection string is missing.");
}
