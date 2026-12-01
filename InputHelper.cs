using System;
using System.Collections.Generic;
using System.Globalization;

namespace dbapp
{
    /// <summary>Thrown when console input ends (Ctrl+Z); returns to the main menu.</summary>
    public class InputClosedException : Exception
    {
    }

    /// <summary>Console input helpers. Every prompt re-asks on bad input.</summary>
    public static class InputHelper
    {
        private static readonly string[] UserDateTime = { "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss" };

        public static string Line(string prompt)
        {
            Console.Write(prompt);
            string? s = Console.ReadLine();
            if (s == null) throw new InputClosedException();
            return s.Trim();
        }

        /// <summary>Text with a length limit. If not required, blank returns null.</summary>
        public static string? Text(string prompt, int maxLen, bool required)
        {
            while (true)
            {
                string s = Line(prompt);
                if (s.Length == 0 && !required) return null;
                if (s.Length == 0) Console.WriteLine("  Required.");
                else if (s.Length > maxLen) Console.WriteLine("  Max " + maxLen + " characters.");
                else return s;
            }
        }

        /// <summary>Whole number between min and max.</summary>
        public static int Number(string prompt, int min, int max)
        {
            while (true)
            {
                if (int.TryParse(Line(prompt), out int n) && n >= min && n <= max) return n;
                Console.WriteLine("  Enter a number from " + min + " to " + max + ".");
            }
        }

        /// <summary>Numbered menu. Returns 1..n, or 0 if zeroLabel is given and chosen.</summary>
        public static int Menu(string? title, IList<string> options, string? zeroLabel)
        {
            if (title != null) Console.WriteLine(title);
            for (int i = 0; i < options.Count; i++) Console.WriteLine($"  [{i + 1}] {options[i]}");
            if (zeroLabel != null) Console.WriteLine("  [0] " + zeroLabel);
            return Number("Choose: ", zeroLabel != null ? 0 : 1, options.Count);
        }

        /// <summary>Menu of ENUM labels. Returns the label, or null for "Any".</summary>
        public static string? EnumChoice(string title, string[] labels, bool allowAny)
        {
            int n = Menu(title, labels, allowAny ? "Any" : null);
            return n == 0 ? null : labels[n - 1];
        }

        /// <summary>Date-time; if blankIsNow, Enter gives the current time.</summary>
        public static DateTime DateTimeValue(string prompt, bool blankIsNow)
        {
            while (true)
            {
                string s = Line(prompt);
                if (s.Length == 0 && blankIsNow)
                {
                    DateTime now = DateTime.Now;
                    return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
                }
                if (DateTime.TryParseExact(s, UserDateTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t))
                    return t;
                Console.WriteLine("  Use yyyy-MM-dd HH:mm, e.g. 2026-11-03 14:30.");
            }
        }

        /// <summary>Date; if optional, Enter returns null.</summary>
        public static DateTime? Date(string prompt, bool optional)
        {
            while (true)
            {
                string s = Line(prompt);
                if (s.Length == 0 && optional) return null;
                if (DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d))
                    return d;
                Console.WriteLine("  Use yyyy-MM-dd, e.g. 2026-01-31.");
            }
        }

        public static int NonNegativeInt(string prompt, int defaultValue)
        {
            while (true)
            {
                string s = Line(prompt);
                if (s.Length == 0) return defaultValue;
                if (int.TryParse(s, out int n) && n >= 0) return n;
                Console.WriteLine("  Enter 0 or more.");
            }
        }

        public static bool Confirm(string prompt)
        {
            while (true)
            {
                string s = Line(prompt).ToLowerInvariant();
                if (s == "y" || s == "yes") return true;
                if (s == "n" || s == "no") return false;
                Console.WriteLine("  Please answer y or n.");
            }
        }

        // ---------- formatting ----------

        /// <summary>DATETIME shown without seconds, or "-" if null.</summary>
        public static string Show(DateTime? t) =>
            t.HasValue ? t.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "-";

        public static string Full(DateTime t) => t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        public static string Cut(string? s, int max)
        {
            if (s == null) return "-";
            return s.Length <= max ? s : s.Substring(0, max - 3) + "...";
        }
    }
}
