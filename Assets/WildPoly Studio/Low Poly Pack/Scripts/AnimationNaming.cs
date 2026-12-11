using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WildPoly.AnimatedAnimals
{
    public static class AnimationNaming
    {
        public static string CleanClipName(string rawName, string animalName = null)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                return rawName;

            var name = rawName;
            if (name.Contains('|'))
                name = name.Substring(name.LastIndexOf('|') + 1);

            if (!string.IsNullOrEmpty(animalName))
            {
                var prefix = animalName + "_";
                if (name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                    name = name[prefix.Length..];
            }

            name = Regex.Replace(name, @"^Animal_\d+_Rig\|?", string.Empty, RegexOptions.IgnoreCase);
            name = name.Replace("(Y_remove)", string.Empty, System.StringComparison.OrdinalIgnoreCase);
            name = name.Trim('_', ' ');

            return string.IsNullOrEmpty(name) ? rawName : name;
        }

        public static string FormatDisplayName(string input)
        {
            if (string.IsNullOrEmpty(input))
                return input;

            var words = SplitDisplayWords(input);

            var result = string.Join(" ", words.Select(FormatWord));

            return string.IsNullOrEmpty(result) ? input : result;
        }

        public static string FormatCreatureDisplayName(string animalName)
        {
            if (string.IsNullOrEmpty(animalName))
                return animalName;

            var normalized = Regex.Replace(animalName, "([a-z])([A-Z])", "$1 $2").Replace('_', ' ');
            return RemoveNumericTokens(FormatDisplayName(normalized));
        }

        public static string RemoveNumericTokens(string displayName)
        {
            if (string.IsNullOrEmpty(displayName))
                return displayName;

            var words = displayName
                .Split(' ')
                .Where(word => !string.IsNullOrWhiteSpace(word))
                .Where(word => !Regex.IsMatch(word, @"^\d+$"));

            return string.Join(" ", words);
        }

        private static IEnumerable<string> SplitDisplayWords(string input)
        {
            return Regex.Split(input, @"(?<!^)(?=[A-Z])|_|\s")
                .Where(word => !string.IsNullOrWhiteSpace(word));
        }

        private static string FormatWord(string word)
        {
            var lower = word.ToLowerInvariant();
            return char.ToUpper(lower[0]) + (lower.Length > 1 ? lower[1..] : string.Empty);
        }

        public static string GetUniqueStateName(string baseName, ISet<string> usedNames)
        {
            if (usedNames.Add(baseName))
                return baseName;

            for (var index = 2; index < 1000; index++)
            {
                var candidate = $"{baseName}_{index}";
                if (usedNames.Add(candidate))
                    return candidate;
            }

            return baseName;
        }
    }
}
