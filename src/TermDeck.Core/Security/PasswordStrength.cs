namespace TermDeck.Core.Security;

public enum StrengthLevel
{
    None,
    VeryWeak,
    Weak,
    Fair,
    Strong,
    VeryStrong,
}

public sealed record StrengthResult(StrengthLevel Level, double Bits, string Label, string? Hint);

/// <summary>A quick entropy-style estimate with penalties for common patterns. Good enough for a meter.</summary>
public static class PasswordStrength
{
    private static readonly string[] Common =
    {
        "password", "passw0rd", "123456", "12345678", "qwerty", "qwertz", "letmein", "welcome", "admin",
        "root", "monkey", "dragon", "iloveyou", "abc123", "111111", "000000", "secret", "changeme", "default",
        "login", "master", "sunshine", "football", "test", "guest", "toor", "lozinka",
    };

    private static readonly string[] Sequences =
    {
        "abcdefghijklmnopqrstuvwxyz", "qwertyuiopasdfghjklzxcvbnm", "qwertzuiopasdfghjklyxcvbnm", "0123456789",
    };

    public static StrengthResult Evaluate(string? password)
    {
        if (string.IsNullOrEmpty(password)) return new StrengthResult(StrengthLevel.None, 0, "", null);

        int pool = 0;
        bool lower = password.Any(char.IsLower), upper = password.Any(char.IsUpper),
             digit = password.Any(char.IsDigit), symbol = password.Any(c => !char.IsLetterOrDigit(c));
        if (lower) pool += 26;
        if (upper) pool += 26;
        if (digit) pool += 10;
        if (symbol) pool += 33;
        if (password.Any(c => c > 127)) pool += 30;

        // Count "effective" length: repeated runs and keyboard/alphabet sequences add little.
        double effective = 0;
        var lowerPw = password.ToLowerInvariant();
        for (int i = 0; i < password.Length; i++)
        {
            if (i > 0 && password[i] == password[i - 1]) { effective += 0.25; continue; }
            if (i > 1 && IsSequence(lowerPw, i)) { effective += 0.35; continue; }
            effective += 1;
        }

        double bits = effective * Math.Log2(Math.Max(pool, 2));
        string? hint = null;

        var stripped = new string(lowerPw.Where(char.IsLetter).ToArray());
        if (Common.Any(c => lowerPw.Contains(c)) || (stripped.Length >= 4 && Common.Contains(stripped)))
        {
            bits = Math.Min(bits, 20);
            hint = "Contains a very common password.";
        }
        else if (password.Length < 8) hint = "Use at least 12 characters.";
        else if (!(lower && upper && digit) && password.Length < 16) hint = "Mix upper and lower case, digits and symbols, or make it longer.";

        var level = bits switch
        {
            < 28 => StrengthLevel.VeryWeak,
            < 40 => StrengthLevel.Weak,
            < 60 => StrengthLevel.Fair,
            < 80 => StrengthLevel.Strong,
            _ => StrengthLevel.VeryStrong,
        };
        var label = level switch
        {
            StrengthLevel.VeryWeak => "Very weak",
            StrengthLevel.Weak => "Weak",
            StrengthLevel.Fair => "Fair",
            StrengthLevel.Strong => "Strong",
            _ => "Very strong",
        };
        if (level >= StrengthLevel.Strong) hint = null;
        return new StrengthResult(level, Math.Round(bits, 1), label, hint);
    }

    private static bool IsSequence(string s, int i)
    {
        var tri = s.Substring(i - 2, 3);
        foreach (var seq in Sequences)
        {
            if (seq.Contains(tri)) return true;
            if (seq.Contains(new string(tri.Reverse().ToArray()))) return true;
        }
        return false;
    }
}
