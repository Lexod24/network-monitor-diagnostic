using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class InstalledGame
    {
        internal readonly string Name, Source, DirectoryPath, Executable;

        internal InstalledGame(string name, string source, string directoryPath, string executable)
        {
            Name = name;
            Source = source;
            DirectoryPath = directoryPath;
            Executable = executable;
        }

        public override string ToString()
        {
            return Name + "  ·  " + Source;
        }
    }
}
