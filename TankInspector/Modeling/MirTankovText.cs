using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Smellyriver.TankInspector.IO.MoDecoding;

namespace Smellyriver.TankInspector.Modeling
{
    /// <summary>
    /// Mir Tankov (Lesta) ships only Russian and Belarusian texts. With English on, a text is looked up in this order:
    /// 1. our own English for Lesta-only texts (Additional/MirTankovEnglish.txt, "=" lines);
    /// 2. the same text in a World of Tanks client's English .mo files, under the id World of Tanks uses for it
    ///    (">" lines map Lesta ids that differ) or under the same id;
    /// 3. the Russian text with known words replaced ("~" lines) and transliterated (short texts only; long
    ///    descriptions stay Russian rather than becoming unreadable).
    /// No game text is shipped with Tank Inspector: English comes from the user's own World of Tanks client.
    /// </summary>
    internal static class MirTankovText
    {
        private const string TableFile = "Additional/MirTankovEnglish.txt";
        private const int MaxTransliteratedLength = 90;

        /// <summary>Set by the app from Preferences. Changing it needs a restart (texts are cached).</summary>
        public static bool Enabled { get; set; } = true;

        /// <summary>Set by the app: returns a World of Tanks root folder to read English texts from (may return null).</summary>
        public static Func<string> WorldOfTanksFolderProvider { get; set; }

        /// <summary>Set by the app: called whenever a World of Tanks (not Mir Tankov) client is loaded.</summary>
        public static Action<string> WorldOfTanksFolderSeen { get; set; }

        private static readonly object Sync = new object();
        private static Dictionary<string, string> _explicit;
        private static Dictionary<string, string> _redirects;
        private static List<KeyValuePair<Regex, string>> _words;

        private static readonly string[] DefaultWotFolders =
        {
            @"C:\Games\World_of_Tanks_EU", @"C:\Games\World_of_Tanks_NA", @"C:\Games\World_of_Tanks_ASIA",
            @"C:\Games\World_of_Tanks", @"D:\Games\World_of_Tanks_EU", @"D:\Games\World_of_Tanks",
            @"E:\Games\World_of_Tanks_EU", @"E:\Games\World_of_Tanks",
        };

        /// <summary>Mir Tankov keeps texts per language (res\text\ru\lc_messages) and ships Tanki.exe.</summary>
        public static bool IsMirTankov(string rootPath)
        {
            if (string.IsNullOrEmpty(rootPath))
                return false;
            try
            {
                if (File.Exists(Path.Combine(rootPath, "Tanki.exe")))
                    return true;
                return !Directory.Exists(Path.Combine(rootPath, @"res\text\LC_MESSAGES"))
                       && Directory.Exists(Path.Combine(rootPath, @"res\text\ru"));
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool UsesEnglish(string rootPath) => Enabled && IsMirTankov(rootPath);

        /// <summary>Folder name suffix for cached data, so Russian and English caches don't mix.</summary>
        public static string CacheSuffix(string rootPath) => UsesEnglish(rootPath) ? "-en" : string.Empty;

        /// <summary>English .mo folder of a World of Tanks client, or null.</summary>
        public static string FindEnglishTextFolder()
        {
            var candidates = new List<string>();
            try
            {
                var provided = WorldOfTanksFolderProvider?.Invoke();
                if (!string.IsNullOrEmpty(provided))
                    candidates.Add(provided);
            }
            catch (Exception)
            {
            }
            candidates.AddRange(DefaultWotFolders);

            foreach (var root in candidates)
            {
                try
                {
                    if (IsMirTankov(root))
                        continue;
                    var folder = Path.Combine(root, @"res\text\LC_MESSAGES");
                    if (Directory.Exists(folder) && File.Exists(Path.Combine(folder, "ussr_vehicles.mo")))
                        return folder;
                }
                catch (Exception)
                {
                }
            }
            return null;
        }

        private static void EnsureTable()
        {
            if (_explicit != null)
                return;
            lock (Sync)
            {
                if (_explicit != null)
                    return;
                var explicitTexts = new Dictionary<string, string>(StringComparer.Ordinal);
                var redirects = new Dictionary<string, string>(StringComparer.Ordinal);
                var words = new List<KeyValuePair<string, string>>();
                try
                {
                    if (File.Exists(TableFile))
                    {
                        foreach (var raw in File.ReadAllLines(TableFile, Encoding.UTF8))
                        {
                            if (raw.Length < 3 || raw[0] == '#')
                                continue;
                            var tab = raw.IndexOf('\t');
                            if (tab < 2)
                                continue;
                            var key = raw.Substring(1, tab - 1);
                            var value = raw.Substring(tab + 1);
                            switch (raw[0])
                            {
                                case '=': explicitTexts[key] = value; break;
                                case '>': redirects[key] = value; break;
                                case '~': words.Add(new KeyValuePair<string, string>(key, value)); break;
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    // missing / broken table: transliteration still works
                }

                _words = words
                    .OrderByDescending(w => w.Key.Length)
                    .Select(w => new KeyValuePair<Regex, string>(
                        new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(w.Key) + @"(?![\p{L}\p{N}])", RegexOptions.CultureInvariant),
                        w.Value))
                    .ToList();
                _redirects = redirects;
                _explicit = explicitTexts;
            }
        }

        /// <summary>English for one text; <paramref name="russian"/> is what the Mir Tankov client has.</summary>
        public static string Translate(string baseName, string messageId, string russian, Func<string, MoData> english)
        {
            EnsureTable();
            var id = baseName + ":" + messageId;

            if (_explicit.TryGetValue(id, out var own))
                return own;

            if (english != null)
            {
                if (_redirects.TryGetValue(id, out var target))
                {
                    var colon = target.IndexOf(':');
                    if (colon > 0)
                    {
                        var data = english(target.Substring(0, colon));
                        if (data != null && data.StringsTable.TryGetValue(target.Substring(colon + 1), out var redirected))
                            return redirected;
                    }
                }

                var same = english(baseName);
                if (same != null && same.StringsTable.TryGetValue(messageId, out var text))
                    return text;
            }

            return Transliterate(russian);
        }

        private static bool IsCyrillic(char c) => c >= '\u0400' && c <= '\u04FF';

        public static string Transliterate(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.Any(IsCyrillic))
                return text;
            if (text.Length > MaxTransliteratedLength || text.IndexOf('\n') >= 0)
                return text;   // a description: better in Russian than as transliterated gibberish

            EnsureTable();
            var s = text;
            // "обр. 1941 г." -> "mod. 1941"
            s = Regex.Replace(s, @"обр\.\s*(\d{4})\s*г\.", "mod. $1");
            s = Regex.Replace(s, @"(\d{4})\s*г\.", "$1");
            s = Regex.Replace(s, @"вып\.\s*", "");
            foreach (var word in _words)
                s = word.Key.Replace(s, word.Value);
            s = s.Replace('«', '"').Replace('»', '"');

            var builder = new StringBuilder(s.Length + 8);
            for (var i = 0; i < s.Length; ++i)
            {
                var c = s[i];
                if (!IsCyrillic(c))
                {
                    builder.Append(c);
                    continue;
                }
                // "2х В-11" (Cyrillic х used as a multiplication sign)
                if ((c == 'х' || c == 'Х') && i > 0 && char.IsDigit(s[i - 1]) && (i + 1 == s.Length || !char.IsLetter(s[i + 1])))
                {
                    builder.Append('x');
                    continue;
                }
                // Cyrillic look-alikes inside Latin words ("Мk. 1", "АРBC-T", "Merkava М48" typed with Cyrillic letters)
                if (TokenHasLatin(s, i) && LookAlike.TryGetValue(c, out var latin))
                {
                    builder.Append(latin);
                    continue;
                }
                builder.Append(Letter(c, i + 1 < s.Length && char.IsLower(s[i + 1])));
            }
            return builder.ToString();
        }

        private static bool TokenHasLatin(string s, int index)
        {
            int start = index, end = index;
            while (start > 0 && char.IsLetterOrDigit(s[start - 1])) --start;
            while (end < s.Length - 1 && char.IsLetterOrDigit(s[end + 1])) ++end;
            for (var i = start; i <= end; ++i)
                if ((s[i] >= 'A' && s[i] <= 'Z') || (s[i] >= 'a' && s[i] <= 'z'))
                    return true;
            // a lone look-alike right after a Latin word ("Merkava М48")
            return false;
        }

        private static readonly Dictionary<char, char> LookAlike = new Dictionary<char, char>
        {
            {'А','A'},{'В','B'},{'Е','E'},{'К','K'},{'М','M'},{'Н','H'},{'О','O'},{'Р','P'},{'С','C'},{'Т','T'},{'Х','X'},
            {'а','a'},{'е','e'},{'о','o'},{'р','p'},{'с','c'},{'х','x'},{'у','y'},
        };

        private static string Letter(char c, bool nextIsLower)
        {
            var lower = char.ToLowerInvariant(c);
            string t;
            switch (lower)
            {
                case 'а': t = "a"; break;
                case 'б': t = "b"; break;
                case 'в': t = "v"; break;
                case 'г': t = "g"; break;
                case 'д': t = "d"; break;
                case 'е': t = "e"; break;
                case 'ё': t = "yo"; break;
                case 'ж': t = "zh"; break;
                case 'з': t = "z"; break;
                case 'и': t = "i"; break;
                case 'й': t = "y"; break;
                case 'к': t = "k"; break;
                case 'л': t = "l"; break;
                case 'м': t = "m"; break;
                case 'н': t = "n"; break;
                case 'о': t = "o"; break;
                case 'п': t = "p"; break;
                case 'р': t = "r"; break;
                case 'с': t = "s"; break;
                case 'т': t = "t"; break;
                case 'у': t = "u"; break;
                case 'ф': t = "f"; break;
                case 'х': t = "kh"; break;
                case 'ц': t = "ts"; break;
                case 'ч': t = "ch"; break;
                case 'ш': t = "sh"; break;
                case 'щ': t = "shch"; break;
                case 'ъ': t = ""; break;
                case 'ы': t = "y"; break;
                case 'ь': t = ""; break;
                case 'э': t = "e"; break;
                case 'ю': t = "yu"; break;
                case 'я': t = "ya"; break;
                case 'і': t = "i"; break;
                case 'ў': t = "w"; break;
                default: return c.ToString();
            }
            if (t.Length == 0 || c == lower)
                return t;
            // upper case: "Ш" -> "SH" in all-caps designations (ШКВ), "Sh" before lower case letters
            return nextIsLower || t.Length == 1 ? char.ToUpperInvariant(t[0]) + t.Substring(1) : t.ToUpperInvariant();
        }
    }
}
