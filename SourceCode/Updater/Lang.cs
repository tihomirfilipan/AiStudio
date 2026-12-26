using System;
using System.Globalization;

namespace AgOpenGPS.Updater
{
    /// <summary>Texts of the updater: English and Croatian.</summary>
    public static class Lang
    {
        /// <summary>The language of AgOpenGPS (--language), the one of Windows when it is not given.</summary>
        public static bool IsCroatian { get; private set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "hr";

        public static void Set(string language)
        {
            IsCroatian = language != null && language.StartsWith("hr", StringComparison.OrdinalIgnoreCase);
        }

        public static string T(string en, string hr) => IsCroatian ? hr : en;
    }
}
