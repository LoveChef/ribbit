using System;
using System.Globalization;

namespace Ribbit;

static class Text
{
    public static readonly bool Swedish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "sv";
    public static string L(string en, string sv) => Swedish ? sv : en;
}

class ControlError : Exception
{
    public ControlError(string message) : base(message) { }
}
