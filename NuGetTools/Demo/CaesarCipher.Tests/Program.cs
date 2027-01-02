using CaesarCipher;

Equal("Тулезх, плу!", Caesar.Encrypt("Привет, мир!"), "русский текст");
Equal("Привет, мир!", Caesar.Decrypt("Тулезх, плу!"), "русский обратно");
Equal("Khoor, Zruog!", Caesar.Encrypt("Hello, World!"), "английский текст");
Equal("Hello, World!", Caesar.Decrypt("Khoor, Zruog!"), "английский обратно");

Equal("c", Caesar.Encrypt("z"), "граница z→c");
Equal("в", Caesar.Encrypt("я"), "граница я→в");
Equal("и", Caesar.Encrypt("ё"), "граница ё→и");

Equal("CdC", Caesar.Encrypt("ZaZ"), "регистр сохраняется");
Equal("ZaZ", Caesar.Decrypt("CdC"), "регистр обратно");

Equal("d-e 1!", Caesar.Encrypt("a-b 1!"), "не-буквы без изменений");
Equal("a-b 1!", Caesar.Decrypt("d-e 1!"), "не-буквы обратно");

Equal("def", Caesar.Encrypt("abc"), "сдвиг по умолчанию 3");
Equal("abc", Caesar.Decrypt("def"), "сдвиг по умолчанию 3 обратно");

Console.WriteLine("OK");

static void Equal(string expected, string actual, string name)
{
    if (expected != actual)
        throw new InvalidOperationException($"{name}: ожидалось «{expected}», получено «{actual}»");
}