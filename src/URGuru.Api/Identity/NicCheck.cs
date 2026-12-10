using System.Text.RegularExpressions;

namespace URGuru.Api.Identity;

// This is a format and birth-date consistency check, not official NIC verification.
public static class NicCheck
{
    public static string Evaluate(string nic, DateOnly birthDate)
    {
        var value = nic.Trim().ToUpperInvariant();
        int year, day;
        if (Regex.IsMatch(value, @"\A[0-9]{9}[VX]\z"))
        {
            // The old form encodes only two year digits. The submitted birth date
            // supplies the century; the two digits must still agree.
            year = birthDate.Year;
            if (year % 100 != int.Parse(value[..2])) return "BirthDateMismatch";
            day = int.Parse(value.Substring(2, 3));
        }
        else if (Regex.IsMatch(value, @"\A[0-9]{12}\z"))
        {
            year = int.Parse(value[..4]);
            day = int.Parse(value.Substring(4, 3));
        }
        else return "InvalidFormat";
        if (year < 1900 || year > DateTime.UtcNow.Year) return "InvalidBirthDate";
        if (day > 500) day -= 500;
        if (day < 1 || day > (DateTime.IsLeapYear(year) ? 366 : 365)) return "InvalidBirthDate";
        return new DateOnly(year, 1, 1).AddDays(day - 1) == birthDate
            ? "Matched" : "BirthDateMismatch";
    }

    public static bool PossibleEquivalent(string a, string b)
    {
        var x = a.Trim().ToUpperInvariant();
        var y = b.Trim().ToUpperInvariant();
        if (x == y) return true;
        // The new form expands YY to YYYY and inserts a zero before the old
        // four-digit serial. Century is ambiguous in the old form, so flag
        // either plausible century for human review.
        static bool Maps(string oldNic, string newNic) =>
            Regex.IsMatch(oldNic, @"\A[0-9]{9}[VX]\z") &&
            Regex.IsMatch(newNic, @"\A[0-9]{12}\z") &&
            (newNic.StartsWith("19", StringComparison.Ordinal) || newNic.StartsWith("20", StringComparison.Ordinal)) &&
            newNic[2..4] == oldNic[..2] && newNic[4..7] == oldNic[2..5] &&
            newNic[7] == '0' && newNic[8..12] == oldNic[5..9];
        return Maps(x, y) || Maps(y, x);
    }
}
