using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.MemberTypes;

public class MemberTypeRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsActive { get; set; }
}

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    public IndexModel(IConfiguration configuration) => _configuration = configuration;

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    public List<MemberTypeRow> Types { get; set; } = [];
    [BindProperty] public string Name { get; set; } = "";
    [BindProperty] public string? Description { get; set; }

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        Name = Name.Trim();
        if (Name.Length is < 2 or > 100)
            ModelState.AddModelError(nameof(Name), "Name must be 2 to 100 characters.");
        if (Description?.Length > 255)
            ModelState.AddModelError(nameof(Description), "Description must be 255 characters or fewer.");
        if (!ModelState.IsValid)
        {
            await LoadAsync();
            return Page();
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = "INSERT INTO member_types (type_name, description) VALUES (@name, @description);";
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", Name);
        command.Parameters.AddWithValue("@description", (object?)Description?.Trim() ?? DBNull.Value);
        try
        {
            await command.ExecuteNonQueryAsync();
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            ModelState.AddModelError(nameof(Name), "That member type already exists.");
            await LoadAsync();
            return Page();
        }
        TempData["Message"] = "Member type added.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(int id, string name, string? description)
    {
        name = name.Trim();
        if (name.Length is < 2 or > 100 || description?.Length > 255)
        {
            TempData["Message"] = "Type name must be 2-100 characters and description 255 characters or fewer.";
            return RedirectToPage();
        }
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = "UPDATE member_types SET type_name=@name, description=@description WHERE member_type_id=@id;";
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@description", (object?)description?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync();
        TempData["Message"] = "Member type updated.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = "UPDATE member_types SET is_active = NOT is_active WHERE member_type_id=@id;";
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync();
        TempData["Message"] = "Member type status updated.";
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        Types.Clear();
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = "SELECT member_type_id, type_name, description, is_active FROM member_types ORDER BY type_name;";
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            Types.Add(new MemberTypeRow
            {
                Id = reader.GetInt32("member_type_id"),
                Name = reader.GetString("type_name"),
                Description = reader.IsDBNull(reader.GetOrdinal("description")) ? null : reader.GetString("description"),
                IsActive = reader.GetBoolean("is_active")
            });
    }
}