using System.Globalization;

namespace SuperShoes;

public static class Formatting
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public static string ToRub(this decimal value) => value.ToString("N0", Ru) + " ₽";

    public static string ToRub2(this decimal value) => value.ToString("N2", Ru) + " ₽";

    public static string ToDay(this DateTime value) => value.ToString("dd.MM.yyyy", Ru);

    public static string ToDayTime(this DateTime value) => value.ToString("dd.MM.yyyy HH:mm", Ru);

    public static string Plural(int count, string one, string few, string many)
    {
        var mod10 = count % 10;
        var mod100 = count % 100;
        if (mod10 == 1 && mod100 != 11) return one;
        if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return few;
        return many;
    }
}