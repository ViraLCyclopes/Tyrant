using System.IO;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// A file in UserData/Tyrant that turns the performance report on: the app (or 'tyrant game performance-report') writes it,
    /// the framework looks once at the start of the game. Players without the app can make the empty file themselves.
    /// </summary>
    public static class PerformanceSwitch
    {
        public const string FileName = "performance-report.flag";

        public static bool IsOn(string tyrantDirectory) => File.Exists(Path.Combine(tyrantDirectory, FileName));

        public static void Set(string tyrantDirectory, bool on)
        {
            var path = Path.Combine(tyrantDirectory, FileName);
            if (!on) File.Delete(path); // no error when it is not there
            else if (!File.Exists(path)) File.WriteAllText(path, "Tyrant writes a performance report to MelonLoader's log while this file is here.");
        }
    }
}
