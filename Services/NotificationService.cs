using MySqlConnector;

namespace ChurchOrganizationSystem.Services;

public static class NotificationService
{
    public static async Task<int> CreateForActiveUsersAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        string title,
        string message)
    {
        const string sql = """
            INSERT INTO notifications (user_id, title, message)
            SELECT user_id, @title, @message
            FROM users
            WHERE is_active = 1;
            """;

        await using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@title", title);
        command.Parameters.AddWithValue("@message", message);
        return await command.ExecuteNonQueryAsync();
    }
}
