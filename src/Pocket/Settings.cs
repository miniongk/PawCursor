// Adapted from PawCursor (MIT). See LICENSE.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security;

namespace Pocket
{
    internal sealed class Settings
    {
        public int Figure, Size = 1, Corner = 3;
        public Point Location;
        public bool Exclude, Paused, Follow = true, Mute = true;
        public bool Parse(string text)
        {
            if (String.IsNullOrWhiteSpace(text) || text.Length > 256) return false;
            string[] fields = text.Trim().Split(',');
            if (fields.Length != 10) return false;
            int[] v = new int[fields.Length];
            for (int i = 0; i < v.Length; i++)
                if (!Int32.TryParse(fields[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]))
                    return false;
            if (v[0] != 4 || v[1] < 0 || v[1] >= Shelf.Count || v[2] < 0 || v[2] > 2 ||
                v[3] < 0 || v[3] > 4)
                return false;
            for (int i = 6; i < v.Length; i++)
                if (v[i] != 0 && v[i] != 1) return false;

            if (Math.Abs((long)v[4]) > 1000000 || Math.Abs((long)v[5]) > 1000000) return false;
            // Commit only after validating the complete record. Secondary screens can have negative coordinates.
            Figure = Shelf.Character(v[1]);
            Size = v[2];
            Corner = v[3];
            Location = new Point(v[4], v[5]);
            Exclude = v[6] == 1;
            Paused = v[7] == 1;
            Follow = v[8] == 1;
            Mute = v[9] == 1;
            return true;
        }

        static string PreferencesPath()
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (String.IsNullOrEmpty(root)) throw new IOException();
            return Path.Combine(root, "PawPocketLive", "preferences.txt");
        }

        public bool Read()
        {
            try
            {
                var file = new FileInfo(PreferencesPath());
                return file.Exists && file.Length <= 256 && Parse(File.ReadAllText(file.FullName));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            return false;
        }
    }
}
