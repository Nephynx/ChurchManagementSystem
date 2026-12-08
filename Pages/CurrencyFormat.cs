using System.Globalization;

namespace ChurchOrganizationSystem.Pages;

public static class CurrencyFormat
{
    public static string PhilippinePeso(decimal amount) =>
        $"₱{amount.ToString("#,##0.00", CultureInfo.InvariantCulture)}";
}
