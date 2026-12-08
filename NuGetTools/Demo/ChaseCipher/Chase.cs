using System.Numerics;
using System.Text;

namespace ChaseCipher;

public static class Chase
{
    private static readonly string[] Table =
    {
        "XUACONZLPφ",
        "BYFM@EGJQω",
        "DKSVHRTWIλ",
    };

    private const string Rows = "123";
    private const string Cols = "1234567890";
    private static readonly string Symbols = string.Concat(Table);

    public static string Encrypt(string word)
    {
        if (string.IsNullOrEmpty(word))
            throw new ArgumentException("Слово не может быть пустым.");

        var upper = word.ToUpperInvariant();
        var top = new StringBuilder(upper.Length);
        var bottom = new StringBuilder(upper.Length);
        foreach (var ch in upper)
        {
            var index = Symbols.IndexOf(ch);
            if (index < 0)
                throw new ArgumentException($"Неизвестный символ: {ch}");
            top.Append(Rows[index / 10]);
            bottom.Append(Cols[index % 10]);
        }

        var bottomDigits = (BigInteger.Parse(bottom.ToString()) * 9).ToString()
            .PadLeft(top.Length, '0');
        var topDigits = top.ToString().PadLeft(bottomDigits.Length, '1');

        var result = new StringBuilder(bottomDigits.Length);
        for (var i = 0; i < topDigits.Length; i++)
            result.Append(Table[topDigits[i] - '1'][Cols.IndexOf(bottomDigits[i])]);
        return result.ToString();
    }
}
