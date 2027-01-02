using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TeamBonk.Common
{
    /// <summary>A log that can be shown to everybody: no addresses, invite codes, Steam accounts, player names or the name of the Windows user.</summary>
    public static class ProblemReport
    {
        /// <summary>GitHub takes 65,536 characters in one go, and whoever reports something wants to write a few of their own.</summary>
        public const int Longest = 58_000;

        private const int MostProblems = 40, LongestLine = 400, MostExceptions = 8, ExceptionLines = 7;

        private static readonly (Regex What, string Instead)[] secrets =
        {
            (new Regex(@"\b\d{1,3}(\.\d{1,3}){3}(:\d+)?\b"), "<address>"),
            (new Regex(@"(?<![\w:])(?:[0-9a-fA-F]{1,4}:){4,7}[0-9a-fA-F]{1,4}(?!\w)|(?<![\w:])(?:[0-9a-fA-F]{1,4}:){1,6}:(?:[0-9a-fA-F]{1,4}(?::[0-9a-fA-F]{1,4})*)?(?!\w)"), "<address>"),
            (new Regex(@"\b(TB|TS|RE)-[A-Za-z0-9-]{6,}"), "<code>"),
            (new Regex(@"\b(7656\d{13}|10977\d{13})\b"), "<steam>"),
            (new Regex(@"(?<=[\\/](?:Users|home)[\\/])[^\\/\r\n""]+", RegexOptions.IgnoreCase), "<user>"),
        };

        public static string Mask(string text, IEnumerable<string> names)
        {
            foreach (var (what, instead) in secrets)
            {
                text = what.Replace(text, instead);
            }

            var number = 0;
            foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().OrderByDescending(n => n.Length))
            {
                number++;
                text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", $"<player {number}>");
            }

            return text;
        }

        /// <summary>What went wrong, each kind once with how often, and then the end of the log, as much as fits.</summary>
        /// <param name="unityLog">The game's own log, the only place with where an exception came from.</param>
        public static string Make(string about, IReadOnlyList<string> log, IEnumerable<string> names, IReadOnlyList<string>? unityLog = null)
        {
            var lines = log.Where(l => l.Length > 0 && !l.Contains("Il2CppInterop]") && !l.StartsWith("[Debug", StringComparison.Ordinal)).Select(l => l.Length > LongestLine ? l[..LongestLine] + "..." : l).ToList();
            var problems = lines.Where(l => l.StartsWith("[Error", StringComparison.Ordinal) || l.StartsWith("[Warning", StringComparison.Ordinal) || l.StartsWith("[Fatal", StringComparison.Ordinal))
                .GroupBy(l => Regex.Replace(l, @"\d+", "#"))
                .OrderBy(g => g.Key.StartsWith("[Warning", StringComparison.Ordinal)).ThenByDescending(g => g.Count())
                .Take(MostProblems)
                .Select(g => $"{g.Count()}x {g.First()}");
            var known = names.ToList();
            var head = Mask($"{about}\n\nProblems:\n{string.Join("\n", problems)}\n\n{Exceptions(unityLog)}End of the log:\n", known);

            var tail = new List<string>();
            var room = Longest - head.Length;
            for (var i = lines.Count - 1; i >= 0; i--)
            {
                var line = Mask(lines[i], known);
                room -= line.Length + 1;
                if (room < 0)
                {
                    break;
                }

                tail.Add(line);
            }

            tail.Reverse();
            return new StringBuilder(head).AppendJoin('\n', tail).ToString();
        }

        private static string Exceptions(IReadOnlyList<string>? unityLog)
        {
            if (unityLog == null)
            {
                return "";
            }

            var found = new List<string>();
            for (var i = 0; i < unityLog.Count; i++)
            {
                if (Regex.IsMatch(unityLog[i], @"^[\w.]*Exception\b"))
                {
                    found.Add(string.Join("\n", unityLog.Skip(i).Take(ExceptionLines).TakeWhile(l => l.Length > 0)
                        .Select(l => l.Length > LongestLine ? l[..LongestLine] + "..." : l)));
                }
            }

            return found.Count == 0 ? "" : $"Exceptions:\n{string.Join("\n", found.GroupBy(e => e).OrderByDescending(g => g.Count()).Take(MostExceptions).Select(g => $"{g.Count()}x {g.Key}"))}\n\n";
        }
    }
}
