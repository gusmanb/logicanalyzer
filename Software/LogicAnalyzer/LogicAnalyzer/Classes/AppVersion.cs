using System;
using System.Reflection;

namespace LogicAnalyzer.Classes
{
    /// <summary>
    /// Single source of the version shown to the user. It comes from the Version property of LogicAnalyzer.csproj,
    /// only major and minor are displayed.
    /// </summary>
    public static class AppVersion
    {
        public static string Short
        {
            get
            {
                Version version = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0);
                return $"{version.Major}.{version.Minor}";
            }
        }

        public static string Title { get { return $"LogicAnalyzer {Short}"; } }
    }
}
