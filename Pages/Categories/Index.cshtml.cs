using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Categories;

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    public IndexModel(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public class CategoryRow
    {
        public int CategoryId { get; set; }
        public string CategoryName { get; set; } = "";
        public string? Description { get; set; }
    }

    public class MemberChoice
    {
        public int MemberId { get; set; }
        public string MembershipNumber { get; set; } = "";
        public string FirstName { get; set; } = "";
        public string? MiddleName { get; set; }
        public string LastName { get; set; } = "";
        public bool IsAssigned { get; set; }

        public string FullName =>
            string.Join(" ", new[] { FirstName, MiddleName, LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    public List<CategoryRow> Categories { get; set; } = [];
    public List<MemberChoice> Members { get; set; } = [];
    public int? SelectedCategoryId { get; set; }
    public CategoryRow? SelectedCategory =>
        Categories.FirstOrDefault(category =>
            category.CategoryId == SelectedCategoryId);
    public int AssignedCount => Members.Count(member => member.IsAssigned);
    public int TotalMemberCount => Members.Count;

    [BindProperty(Name = "view", SupportsGet = true)]
    public string ViewMode { get; set; } = "view";

    [BindProperty]
    public List<int>? SelectedMemberIds { get; set; }

    [BindProperty]
    public string NewCategoryName { get; set; } = "";

    [BindProperty]
    public string? NewCategoryDescription { get; set; }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "The database connection string is missing.");

    public async Task OnGetAsync(int? categoryId)
    {
        if (ViewMode is not ("view" or "manage" or "add"))
            ViewMode = "view";

        await LoadPageDataAsync(categoryId);
    }

    private async Task LoadPageDataAsync(int? requestedCategoryId)
    {
        Categories = [];
        Members = [];

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string categoriesSql = """
            SELECT category_id, category_name, description
            FROM member_categories
            ORDER BY category_name;
            """;

        await using (var command = new MySqlCommand(categoriesSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                Categories.Add(new CategoryRow
                {
                    CategoryId = reader.GetInt32("category_id"),
                    CategoryName = reader.GetString("category_name"),
                    Description = reader.IsDBNull(reader.GetOrdinal("description"))
                        ? null : reader.GetString("description")
                });
            }
        }

        if (Categories.Count == 0)
        {
            SelectedCategoryId = null;
            return;
        }

        SelectedCategoryId = requestedCategoryId is int requestedId
            && Categories.Any(category =>
                category.CategoryId == requestedId)
                ? requestedId
                : Categories[0].CategoryId;

        if (ViewMode is not ("view" or "manage"))
            return;

        var assignedIds = new HashSet<int>();
        const string assignedSql = """
            SELECT member_id
            FROM member_category_assignments
            WHERE category_id = @categoryId;
            """;

        await using (var command = new MySqlCommand(assignedSql, connection))
        {
            command.Parameters.AddWithValue(
                "@categoryId", SelectedCategoryId.Value);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                assignedIds.Add(reader.GetInt32("member_id"));
        }

        const string membersSql = """
            SELECT member_id, membership_number, first_name,
                   middle_name, last_name
            FROM members
            ORDER BY last_name, first_name, membership_number;
            """;

        await using (var command = new MySqlCommand(membersSql, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                int memberId = reader.GetInt32("member_id");
                Members.Add(new MemberChoice
                {
                    MemberId = memberId,
                    MembershipNumber = reader.GetString("membership_number"),
                    FirstName = reader.GetString("first_name"),
                    MiddleName = reader.IsDBNull(reader.GetOrdinal("middle_name"))
                        ? null : reader.GetString("middle_name"),
                    LastName = reader.GetString("last_name"),
                    IsAssigned = assignedIds.Contains(memberId)
                });
            }
        }
    }

    public async Task<IActionResult> OnPostCreateCategoryAsync()
    {
        string name = (NewCategoryName ?? "").Trim();
        string? description = string.IsNullOrWhiteSpace(NewCategoryDescription)
            ? null
            : NewCategoryDescription.Trim();

        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            TempData["CategoryError"] =
                "Enter a category name between 1 and 100 characters.";
            return RedirectToPage("/Categories/Index", new { view = "add" });
        }

        if (description?.Length > 255)
        {
            TempData["CategoryError"] =
                "The description cannot exceed 255 characters.";
            return RedirectToPage("/Categories/Index", new { view = "add" });
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            INSERT INTO member_categories (category_name, description)
            VALUES (@name, @description);
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue(
            "@description", (object?)description ?? DBNull.Value);

        try
        {
            await command.ExecuteNonQueryAsync();
            TempData["CategoryMessage"] = "Category created successfully.";
            return RedirectToPage("/Categories/Index", new { view = "add" });
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            TempData["CategoryError"] =
                "That category name already exists.";
            return RedirectToPage("/Categories/Index", new { view = "add" });
        }
    }

    public async Task<IActionResult> OnPostSaveAssignmentsAsync(int categoryId)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        try
        {
            const string checkSql = """
                SELECT category_id
                FROM member_categories
                WHERE category_id = @categoryId
                FOR UPDATE;
                """;

            await using (var checkCommand = new MySqlCommand(
                checkSql, connection, transaction))
            {
                checkCommand.Parameters.AddWithValue("@categoryId", categoryId);
                var existingCategoryId = await checkCommand.ExecuteScalarAsync();
                if (existingCategoryId is null)
                {
                    await transaction.RollbackAsync();
                    return NotFound();
                }
            }

            const string deleteSql = """
                DELETE FROM member_category_assignments
                WHERE category_id = @categoryId;
                """;

            await using (var deleteCommand = new MySqlCommand(
                deleteSql, connection, transaction))
            {
                deleteCommand.Parameters.AddWithValue("@categoryId", categoryId);
                await deleteCommand.ExecuteNonQueryAsync();
            }

            const string insertSql = """
                INSERT INTO member_category_assignments
                    (member_id, category_id)
                SELECT member_id, @categoryId
                FROM members
                WHERE member_id = @memberId;
                """;

            int savedCount = 0;
            foreach (int memberId in (SelectedMemberIds ?? []).Distinct())
            {
                await using var insertCommand = new MySqlCommand(
                    insertSql, connection, transaction);
                insertCommand.Parameters.AddWithValue("@memberId", memberId);
                insertCommand.Parameters.AddWithValue("@categoryId", categoryId);
                savedCount += await insertCommand.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
            TempData["CategoryMessage"] =
                $"Assignments saved successfully. {savedCount} member(s) assigned.";
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return RedirectToPage("/Categories/Index", new
        {
            view = "manage",
            categoryId
        });
    }
}
