namespace TooGoodToGo.Identity;

/// <summary>Normalizes Kyrgyz mobile numbers to E.164 (+996XXXXXXXXX).</summary>
public static class PhoneNumber
{
    public static bool TryNormalize(string? input, out string e164)
    {
        e164 = "";
        if (string.IsNullOrWhiteSpace(input)) return false;

        var digits = new string(input.Where(char.IsDigit).ToArray());

        if (digits.Length == 9) digits = "996" + digits;                           // 555123456
        else if (digits.Length == 10 && digits[0] == '0') digits = "996" + digits[1..]; // 0555123456

        if (digits.Length != 12 || !digits.StartsWith("996", StringComparison.Ordinal)) return false;

        e164 = "+" + digits;
        return true;
    }
}
