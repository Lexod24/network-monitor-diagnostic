using System;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal static class LanguageFormat
    {
        internal static string Format(AppLanguage language, string key, params object[] args)
        {
            return String.Format(CultureFor(language), TranslationLookup.Get(language, key), args);
        }

        internal static CultureInfo CultureFor(AppLanguage language)
        {
            string culture = language == AppLanguage.Romanian ? "ro-RO" : language == AppLanguage.French ? "fr-FR" : language == AppLanguage.Spanish ? "es-ES" : language == AppLanguage.Italian ? "it-IT" : language == AppLanguage.German ? "de-DE" : language == AppLanguage.Portuguese ? "pt-PT" : "en-US";
            return CultureInfo.GetCultureInfo(culture);
        }
    }
}
