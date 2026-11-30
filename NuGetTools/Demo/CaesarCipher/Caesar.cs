namespace CaesarCipher;

public static class Caesar
{
    private const string English = "abcdefghijklmnopqrstuvwxyz";
    private const string RussianAlphabet = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";

    public static string Encrypt(string text, int shift = 3) => Shift(text, shift);

    public static string Decrypt(string text, int shift = 3) => Shift(text, -shift);

    private static string Shift(string text, int shift)
    {
        var result = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            result[i] = ShiftChar(c, English, shift)
                ?? ShiftChar(c, RussianAlphabet, shift)
                ?? c;
        }

        return new string(result);
    }

    private static char? ShiftChar(char c, string alphabet, int shift)
    {
        int index = alphabet.IndexOf(char.ToLowerInvariant(c));
        if (index < 0)
            return null;

        int shifted = (index + shift % alphabet.Length + alphabet.Length) % alphabet.Length;
        char mapped = alphabet[shifted];
        return char.IsUpper(c) ? char.ToUpperInvariant(mapped) : mapped;
    }
}