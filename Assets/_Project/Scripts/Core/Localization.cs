using System;
using System.Collections.Generic;
using System.Text;

namespace Project.Core
{
    public enum Lang { FR, EN, AR }

    /// <summary>
    /// FR / EN / AR strings for instructions, subtitles, signage and the report. Entries are registered
    /// by each module (Loc.Add) so the table stays next to the code that uses it. Arabic is returned
    /// shaped and in visual order (TextMeshPro has no shaping engine), see <see cref="ArabicShaper"/>.
    /// </summary>
    public static class Loc
    {
        struct Entry { public string fr, en, ar, arShaped; }

        static readonly Dictionary<string, Entry> s_Table = new Dictionary<string, Entry>(256, StringComparer.Ordinal);
        static Lang s_Current = Lang.FR;

        public static event Action<Lang> Changed;

        public static Lang Current
        {
            get => s_Current;
            set { if (s_Current == value) return; s_Current = value; Changed?.Invoke(value); }
        }

        public static bool IsRtl => s_Current == Lang.AR;

        public static void Add(string key, string fr, string en, string ar)
        {
            s_Table[key] = new Entry { fr = fr, en = en, ar = ar, arShaped = null };
        }

        public static bool Has(string key) => key != null && s_Table.ContainsKey(key);

        /// <summary>Localized string for the current language (Arabic already shaped). Unknown keys are returned as-is.</summary>
        public static string T(string key) => T(key, s_Current);

        public static string T(string key, Lang lang)
        {
            if (key == null) return string.Empty;
            if (!s_Table.TryGetValue(key, out var e)) return key;
            switch (lang)
            {
                case Lang.EN: return e.en ?? e.fr ?? key;
                case Lang.AR:
                    if (string.IsNullOrEmpty(e.ar)) return e.fr ?? key;
                    if (e.arShaped == null)
                    {
                        e.arShaped = ArabicShaper.Shape(e.ar);
                        s_Table[key] = e;
                    }
                    return e.arShaped;
                default: return e.fr ?? e.en ?? key;
            }
        }

        /// <summary>The three languages on one line ("FEU / FIRE / حريق") - signage.</summary>
        public static string Tri(string key) => T(key, Lang.FR) + "  /  " + T(key, Lang.EN) + "  /  " + T(key, Lang.AR);
    }

    /// <summary>
    /// Minimal Arabic shaper: maps letters to their contextual presentation forms (isolated, final,
    /// initial, medial), handles the lam-alef ligatures and reverses the run for left-to-right renderers.
    /// Digits and Latin runs keep their order.
    /// </summary>
    public static class ArabicShaper
    {
        // letter -> (isolated, final, initial, medial); initial/medial = 0 when the letter does not join forward.
        static readonly Dictionary<char, char[]> s_Forms = new Dictionary<char, char[]>
        {
            { 'ء', new[] { 'ﺀ', 'ﺀ', '\0', '\0' } },
            { 'آ', new[] { 'ﺁ', 'ﺂ', '\0', '\0' } },
            { 'أ', new[] { 'ﺃ', 'ﺄ', '\0', '\0' } },
            { 'ؤ', new[] { 'ﺅ', 'ﺆ', '\0', '\0' } },
            { 'إ', new[] { 'ﺇ', 'ﺈ', '\0', '\0' } },
            { 'ئ', new[] { 'ﺉ', 'ﺊ', 'ﺋ', 'ﺌ' } },
            { 'ا', new[] { 'ﺍ', 'ﺎ', '\0', '\0' } },
            { 'ب', new[] { 'ﺏ', 'ﺐ', 'ﺑ', 'ﺒ' } },
            { 'ة', new[] { 'ﺓ', 'ﺔ', '\0', '\0' } },
            { 'ت', new[] { 'ﺕ', 'ﺖ', 'ﺗ', 'ﺘ' } },
            { 'ث', new[] { 'ﺙ', 'ﺚ', 'ﺛ', 'ﺜ' } },
            { 'ج', new[] { 'ﺝ', 'ﺞ', 'ﺟ', 'ﺠ' } },
            { 'ح', new[] { 'ﺡ', 'ﺢ', 'ﺣ', 'ﺤ' } },
            { 'خ', new[] { 'ﺥ', 'ﺦ', 'ﺧ', 'ﺨ' } },
            { 'د', new[] { 'ﺩ', 'ﺪ', '\0', '\0' } },
            { 'ذ', new[] { 'ﺫ', 'ﺬ', '\0', '\0' } },
            { 'ر', new[] { 'ﺭ', 'ﺮ', '\0', '\0' } },
            { 'ز', new[] { 'ﺯ', 'ﺰ', '\0', '\0' } },
            { 'س', new[] { 'ﺱ', 'ﺲ', 'ﺳ', 'ﺴ' } },
            { 'ش', new[] { 'ﺵ', 'ﺶ', 'ﺷ', 'ﺸ' } },
            { 'ص', new[] { 'ﺹ', 'ﺺ', 'ﺻ', 'ﺼ' } },
            { 'ض', new[] { 'ﺽ', 'ﺾ', 'ﺿ', 'ﻀ' } },
            { 'ط', new[] { 'ﻁ', 'ﻂ', 'ﻃ', 'ﻄ' } },
            { 'ظ', new[] { 'ﻅ', 'ﻆ', 'ﻇ', 'ﻈ' } },
            { 'ع', new[] { 'ﻉ', 'ﻊ', 'ﻋ', 'ﻌ' } },
            { 'غ', new[] { 'ﻍ', 'ﻎ', 'ﻏ', 'ﻐ' } },
            { 'ف', new[] { 'ﻑ', 'ﻒ', 'ﻓ', 'ﻔ' } },
            { 'ق', new[] { 'ﻕ', 'ﻖ', 'ﻗ', 'ﻘ' } },
            { 'ك', new[] { 'ﻙ', 'ﻚ', 'ﻛ', 'ﻜ' } },
            { 'ل', new[] { 'ﻝ', 'ﻞ', 'ﻟ', 'ﻠ' } },
            { 'م', new[] { 'ﻡ', 'ﻢ', 'ﻣ', 'ﻤ' } },
            { 'ن', new[] { 'ﻥ', 'ﻦ', 'ﻧ', 'ﻨ' } },
            { 'ه', new[] { 'ﻩ', 'ﻪ', 'ﻫ', 'ﻬ' } },
            { 'و', new[] { 'ﻭ', 'ﻮ', '\0', '\0' } },
            { 'ى', new[] { 'ﻯ', 'ﻰ', '\0', '\0' } },
            { 'ي', new[] { 'ﻱ', 'ﻲ', 'ﻳ', 'ﻴ' } },
        };

        static bool IsArabic(char c) => (c >= '؀' && c <= 'ۿ') || (c >= 'ﭐ' && c <= '﻿');
        static bool IsHaraka(char c) => c >= 'ً' && c <= 'ٟ';
        static bool JoinsForward(char c) => s_Forms.TryGetValue(c, out var f) && f[2] != '\0';
        static bool Joins(char c) => s_Forms.ContainsKey(c);

        public static string Shape(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            // 1. contextual forms (logical order)
            var shaped = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (!s_Forms.TryGetValue(c, out var forms)) { shaped.Append(c); continue; }
                char prev = PrevLetter(text, i), next = NextLetter(text, i);
                // lam-alef ligature
                if (c == 'ل' && (next == 'ا' || next == 'آ' || next == 'أ' || next == 'إ'))
                {
                    bool joinPrev = prev != '\0' && JoinsForward(prev);
                    char lig;
                    switch (next)
                    {
                        case 'آ': lig = joinPrev ? 'ﻶ' : 'ﻵ'; break;
                        case 'أ': lig = joinPrev ? 'ﻸ' : 'ﻷ'; break;
                        case 'إ': lig = joinPrev ? 'ﻺ' : 'ﻹ'; break;
                        default: lig = joinPrev ? 'ﻼ' : 'ﻻ'; break;
                    }
                    shaped.Append(lig);
                    i = NextLetterIndex(text, i);
                    continue;
                }
                bool fromPrev = prev != '\0' && JoinsForward(prev);
                bool toNext = next != '\0' && Joins(next) && forms[2] != '\0';
                char outc;
                if (fromPrev && toNext) outc = forms[3];
                else if (fromPrev) outc = forms[1];
                else if (toNext) outc = forms[2];
                else outc = forms[0];
                shaped.Append(outc);
            }
            // 2. visual order: reverse the whole line, then re-reverse Latin/digit runs.
            var s = shaped.ToString().ToCharArray();
            Array.Reverse(s);
            int k = 0;
            while (k < s.Length)
            {
                if (IsLtr(s[k]))
                {
                    int start = k;
                    while (k < s.Length && (IsLtr(s[k]) || (s[k] == ' ' && k + 1 < s.Length && IsLtr(s[k + 1])))) k++;
                    Array.Reverse(s, start, k - start);
                }
                else k++;
            }
            for (int i = 0; i < s.Length; i++) s[i] = Mirror(s[i]);
            return new string(s);
        }

        static bool IsLtr(char c) => char.IsLetterOrDigit(c) && !IsArabic(c) || c == '.' || c == ':' || c == '%' || c == '°';

        static char Mirror(char c)
        {
            switch (c)
            {
                case '(': return ')';
                case ')': return '(';
                case '[': return ']';
                case ']': return '[';
                case '<': return '>';
                case '>': return '<';
                default: return c;
            }
        }

        static char PrevLetter(string t, int i)
        {
            for (int j = i - 1; j >= 0; j--) { if (IsHaraka(t[j])) continue; return Joins(t[j]) ? t[j] : '\0'; }
            return '\0';
        }

        static char NextLetter(string t, int i)
        {
            int j = NextLetterIndex(t, i);
            return j < t.Length && Joins(t[j]) ? t[j] : '\0';
        }

        static int NextLetterIndex(string t, int i)
        {
            int j = i + 1;
            while (j < t.Length && IsHaraka(t[j])) j++;
            return j;
        }
    }
}
