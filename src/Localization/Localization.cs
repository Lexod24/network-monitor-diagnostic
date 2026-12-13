using System.Globalization;

namespace NetworkMonitorApp
{
    internal static class Localization
    {
        public static string Get(AppLanguage language, string key)
        {
            return TranslationLookup.Get(language, key);
        }

        public static string Pair(AppLanguage language, string english, string romanian)
        {
            return TranslationLookup.Pair(language, english, romanian);
        }

        public static string Text(AppLanguage language, string english)
        {
            return TranslationLookup.Text(language, english);
        }

        public static string Format(AppLanguage language, string key, params object[] args)
        {
            return LanguageFormat.Format(language, key, args);
        }

        public static CultureInfo CultureFor(AppLanguage language)
        {
            return LanguageFormat.CultureFor(language);
        }

        public static string Event(AppLanguage language, string code)
        {
            return NetworkMessages.Event(language, code);
        }

        public static string Status(AppLanguage language, string status)
        {
            return NetworkMessages.Status(language, status);
        }
    }
}
