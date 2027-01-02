using ChaseCipher;

Equal("ODBPNO", Chase.Encrypt("HELLO"), "HELLO");
Equal("UZ", Chase.Encrypt("A"), "A");
Equal("ODBPNO", Chase.Encrypt("hello"), "строчные буквы");
Equal("LCφλPCU", Chase.Encrypt("PASCAL"), "PASCAL");
Equal("ULYZVGFJSWMHNBPAPETSHUSSXMA", Chase.Encrypt("ABCDEFGHIJKLMNOPQRSTUVWXYZ"),
    "длинное слово (BigInteger)");
Equal("AX@Q", Chase.Encrypt("A@B"), "символ @");

ExpectError("Слово не может быть пустым.", () => Chase.Encrypt(""));
ExpectError("Неизвестный символ: !", () => Chase.Encrypt("A!"));
ExpectError("Неизвестный символ: Φ", () => Chase.Encrypt("φ"));

Console.WriteLine("OK");

static void Equal(string expected, string actual, string name)
{
    if (expected != actual)
        throw new InvalidOperationException($"{name}: ожидалось «{expected}», получено «{actual}»");
}

static void ExpectError(string expected, Action action)
{
    try
    {
        action();
    }
    catch (ArgumentException ex)
    {
        if (ex.Message != expected)
            throw new InvalidOperationException($"Ожидалось «{expected}», получено «{ex.Message}».");
        return;
    }

    throw new InvalidOperationException($"Ожидалось исключение «{expected}».");
}
