using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace ChurchOrganizationSystem.Pages.Notifications;

public class NotificationRow
{
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class IndexModel : PageModel
{
    private readonly IConfiguration _configuration;

    public IndexModel(IConfiguration configuration) => _configuration = configuration;

    public List<NotificationRow> Notifications { get; set; } = [];
    public int UnreadCount { get; set; }

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    private int CurrentUserId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : throw new InvalidOperationException("The signed-in user ID is missing.");

    public async Task OnGetAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string unreadSql = """
            SELECT COUNT(*)
            FROM notifications
            WHERE user_id = @userId AND is_read = 0;
            """;
        await using (var unreadCommand = new MySqlCommand(unreadSql, connection))
        {
            unreadCommand.Parameters.AddWithValue("@userId", CurrentUserId);
            UnreadCount = Convert.ToInt32(await unreadCommand.ExecuteScalarAsync());
        }

        const string notificationsSql = """
            SELECT notification_id, title, message, is_read, created_at
            FROM notifications
            WHERE user_id = @userId
            ORDER BY created_at DESC, notification_id DESC
            LIMIT 100;
            """;
        await using var command = new MySqlCommand(notificationsSql, connection);
        command.Parameters.AddWithValue("@userId", CurrentUserId);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            Notifications.Add(new NotificationRow
            {
                Id = reader.GetInt64("notification_id"),
                Title = reader.GetString("title"),
                Message = reader.GetString("message"),
                IsRead = reader.GetBoolean("is_read"),
                CreatedAt = reader.GetDateTime("created_at")
            });
        }
    }

    public async Task<IActionResult> OnPostMarkReadAsync(long id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            UPDATE notifications
            SET is_read = 1
            WHERE notification_id = @id AND user_id = @userId;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@userId", CurrentUserId);
        await command.ExecuteNonQueryAsync();

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostMarkAllReadAsync()
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        const string sql = """
            UPDATE notifications
            SET is_read = 1
            WHERE user_id = @userId AND is_read = 0;
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@userId", CurrentUserId);
        await command.ExecuteNonQueryAsync();

        return RedirectToPage();
    }
}
