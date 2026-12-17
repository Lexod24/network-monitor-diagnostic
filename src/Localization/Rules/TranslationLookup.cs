using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal static class TranslationLookup
    {
        internal static string Get(AppLanguage language, string key)
        {
            if (language == AppLanguage.English || language == AppLanguage.Romanian) return ApplicationLabels.Get(language, key);
            string[] translated;
            Dictionary<string, string[]> catalog = KeyTranslations.Translations;
            if (catalog.TryGetValue(key, out translated) || UninstallTranslations.Labels.TryGetValue(key, out translated)
                || NetworkTranslations.Labels.TryGetValue(key, out translated))
            {
                int index = (int)language - (int)AppLanguage.French;
                if (index >= 0 && index < translated.Length && !String.IsNullOrWhiteSpace(translated[index])) return translated[index];
            }
            return ApplicationLabels.Get(AppLanguage.English, key);
        }

        internal static string Pair(AppLanguage language, string english, string romanian)
        {
            if (language == AppLanguage.Romanian) return romanian;
            if (language == AppLanguage.English) return english;
            string[] translated;
            return TextTranslations.EnglishTextTranslations.TryGetValue(english, out translated) ? translated[(int)language - (int)AppLanguage.French] : english;
        }

        internal static string Text(AppLanguage language, string english)
        {
            if (language == AppLanguage.Romanian) return english;
            if (language == AppLanguage.English) return english;
            string[] translated;
            return TextTranslations.EnglishTextTranslations.TryGetValue(english, out translated) ? translated[(int)language - (int)AppLanguage.French] : english;
        }
    }
}
