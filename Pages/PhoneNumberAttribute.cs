using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace ChurchOrganizationSystem.Pages;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class PhoneNumberAttribute : ValidationAttribute
{
    private static readonly Regex AllowedCharacters = new(@"^\+?[0-9][0-9\s().-]*[0-9]$", RegexOptions.CultureInvariant);

    public override bool IsValid(object? value)
    {
        if (value is null || string.IsNullOrWhiteSpace(value.ToString()))
            return true;

        var phone = value.ToString()!;
        var digitCount = phone.Count(char.IsDigit);
        return digitCount is >= 7 and <= 15 && AllowedCharacters.IsMatch(phone);
    }
}
