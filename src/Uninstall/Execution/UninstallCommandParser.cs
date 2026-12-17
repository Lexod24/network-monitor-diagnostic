using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NetworkMonitorApp
{
    internal static class UninstallCommandParser
    {
        private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
        private const string Hosts = @"cmd|powershell(?:_ise)?|pwsh|rundll32|wscript|cscript|mshta|msiexec|" +
            @"pythonw?[\d.]*|py|node|javaw?|perl|ruby|php|bash|sh|wsl|regsvr32|installutil|dotnet|msbuild|" +
            @"explorer|conhost|wmic|forfiles|schtasks|reg|runas|control|hh|wt|msdt|autoit3|autohotkey";

        internal static bool Local(string path)
        {
            if (String.IsNullOrEmpty(path) || !Regex.IsMatch(path, @"\A[A-Za-z]:\\") || path.Length <= 3 ||
                path.Substring(3).IndexOfAny(Path.GetInvalidFileNameChars().Where(c => c != '\\').ToArray()) >= 0 ||
                path.Contains("%") || path.Contains("~")) return false;
            foreach (var part in path.Substring(3).Split('\\'))
                if (part.Length == 0 || part.Trim() != part || part.EndsWith(".", StringComparison.Ordinal) ||
                    Regex.IsMatch(part, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", Options)) return false;
            return String.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase);
        }

        internal static string Folder(string location)
        {
            string path = (location ?? "").Trim(' ');
            if (path.Length > 1 && path[0] == '"' && path[path.Length - 1] == '"')
                path = path.Substring(1, path.Length - 2);
            return path.TrimEnd('\\');
        }

        internal static PlanReason Parse(string command, out string exe, out string arguments)
        {
            exe = arguments = "";
            string line = (command ?? "").TrimStart(' ');
            var match = Regex.Match(line, @"\A(?:""([^""]+\.exe)""|([^""]+?\.exe))(?= |\z)", Options);
            if (!match.Success) return PlanReason.InvalidCommand;
            exe = match.Groups[1].Value + match.Groups[2].Value;
            if (!Local(exe)) return PlanReason.InvalidCommand;
            if (Regex.IsMatch(Path.GetFileNameWithoutExtension(exe), @"\A(" + Hosts + @")\z", Options))
                return PlanReason.Interpreter;

            arguments = line.Substring(match.Length).TrimStart(' ');
            if (!Regex.IsMatch(arguments, @"\A[\p{L}\p{Nd} /_.:=,{}""-]*\z") ||
                arguments.Count(c => c == '"') % 2 != 0) return PlanReason.Arguments;
            string flat = arguments.Replace("\"", "");
            if (Regex.IsMatch(flat, @"\b(" + Hosts + @")\b|\.(exe|com|bat|cmd|ps1|vbs?|vbe|js|jse|wsf|hta|dll|msi|lnk|py|sh|pl|rb)\b|://|\.\.", Options))
                return PlanReason.Arguments;
            return PlanReason.None;
        }
    }
}
