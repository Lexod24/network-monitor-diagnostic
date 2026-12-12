using System;
using System.Collections.Generic;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal static partial class Localization
    {
        public static string Get(AppLanguage language, string key)
        {
            if (language == AppLanguage.English || language == AppLanguage.Romanian) return GetEnglishRomanian(language, key);
            string[] translated;
            Dictionary<string, string[]> catalog = Translations;
            if (catalog.TryGetValue(key, out translated))
            {
                int index = (int)language - (int)AppLanguage.French;
                if (index >= 0 && index < translated.Length && !String.IsNullOrWhiteSpace(translated[index])) return translated[index];
            }
            return GetEnglishRomanian(AppLanguage.English, key);
        }

        public static string Pair(AppLanguage language, string english, string romanian)
        {
            if (language == AppLanguage.Romanian) return romanian;
            if (language == AppLanguage.English) return english;
            string[] translated;
            return EnglishTextTranslations.TryGetValue(english, out translated) ? translated[(int)language - (int)AppLanguage.French] : english;
        }

        public static string Text(AppLanguage language, string english)
        {
            if (language == AppLanguage.Romanian) return english;
            if (language == AppLanguage.English) return english;
            string[] translated;
            return EnglishTextTranslations.TryGetValue(english, out translated) ? translated[(int)language - (int)AppLanguage.French] : english;
        }

        public static string Format(AppLanguage language, string key, params object[] args)
        {
            return String.Format(CultureFor(language), Get(language, key), args);
        }

        public static CultureInfo CultureFor(AppLanguage language)
        {
            string culture = language == AppLanguage.Romanian ? "ro-RO" : language == AppLanguage.French ? "fr-FR" : language == AppLanguage.Spanish ? "es-ES" : language == AppLanguage.Italian ? "it-IT" : language == AppLanguage.German ? "de-DE" : language == AppLanguage.Portuguese ? "pt-PT" : "en-US";
            return CultureInfo.GetCultureInfo(culture);
        }
    }
}
