using System;
using System.Globalization;
using System.IO;

namespace Liubai
{
    internal static class WallpaperPreference
    {
        public static Theme Read(string path, out string wallpaperFile)
        {
            wallpaperFile = null;
            string value = PreferenceFile.Read(path);
            if (value == "Night") return Theme.Night;
            if (value.StartsWith("Local\n", StringComparison.Ordinal))
            {
                wallpaperFile = value.Substring("Local\n".Length);
                return Theme.Local;
            }
            return Theme.White;
        }

        public static bool Write(string path, Theme theme, string wallpaperFile)
        {
            return PreferenceFile.Write(path, theme == Theme.Local ? "Local\n" + wallpaperFile : theme.ToString());
        }
    }

    internal static class SessionPreference
    {
        public static bool TryRead(string path, out int duration, out string goal)
        {
            string value = PreferenceFile.Read(path);
            int separator = value.IndexOf('\n');
            duration = 0;
            goal = "";
            if (separator < 1 || !int.TryParse(value.Substring(0, separator),
                NumberStyles.None, CultureInfo.InvariantCulture, out duration) || duration < 1 || duration > 59999)
                return false;
            goal = value.Substring(separator + 1);
            return true;
        }

        public static bool Write(string path, int duration, string goal)
        {
            return PreferenceFile.Write(path, duration.ToString(CultureInfo.InvariantCulture) + "\n" + goal);
        }
    }

    internal static class PreferenceFile
    {
        public static string PathFor(string fileName)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                "Shimu", fileName);
        }

        public static string Read(string path)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        public static bool Write(string path, string value)
        {
            string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(pending, value);
                if (File.Exists(path))
                    File.Replace(pending, path, null);
                else
                    File.Move(pending, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally
            {
                try { File.Delete(pending); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
