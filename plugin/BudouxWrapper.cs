using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace WhosLilaJP
{
    public sealed class BudouxSegmenter
    {
        private readonly Dictionary<string, int> _uw1 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _uw2 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _uw3 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _uw4 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _uw5 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _uw6 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _bw1 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _bw2 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _bw3 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _tw1 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _tw2 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _tw3 = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _tw4 = new Dictionary<string, int>(StringComparer.Ordinal);

        private readonly double _baseScore;

        public int EntryCount { get; }

        private const string LineHeadForbiddenChars =
            "、。，．,.！？!?:;：；・…‥ー〜～ｰﾞﾟ" +
            "」』）)］]｝}〉》】〕〙〛”’'\"" +
            "ぁぃぅぇぉっゃゅょゎヵヶ" +
            "ァィゥェォッャュョヮ" +
            "々ゝゞヽヾ \u3000";

        private const string LineEndForbiddenChars =
            "「『（(［[｛{〈《【〔〘〚“‘";

        private BudouxSegmenter(
            Dictionary<string, Dictionary<string, int>> tables,
            double baseScore,
            int entryCount)
        {
            CopyGroup(tables, "UW1", _uw1);
            CopyGroup(tables, "UW2", _uw2);
            CopyGroup(tables, "UW3", _uw3);
            CopyGroup(tables, "UW4", _uw4);
            CopyGroup(tables, "UW5", _uw5);
            CopyGroup(tables, "UW6", _uw6);
            CopyGroup(tables, "BW1", _bw1);
            CopyGroup(tables, "BW2", _bw2);
            CopyGroup(tables, "BW3", _bw3);
            CopyGroup(tables, "TW1", _tw1);
            CopyGroup(tables, "TW2", _tw2);
            CopyGroup(tables, "TW3", _tw3);
            CopyGroup(tables, "TW4", _tw4);
            _baseScore = baseScore;
            EntryCount = entryCount;
        }

        private static void CopyGroup(
            Dictionary<string, Dictionary<string, int>> tables,
            string key,
            Dictionary<string, int> target)
        {
            if (tables.TryGetValue(key, out var src))
            {
                foreach (var kv in src)
                {
                    target[kv.Key] = kv.Value;
                }
            }
        }

        public static BudouxSegmenter LoadFromEmbeddedResource(Assembly assembly, string resourceName)
        {
            if (assembly == null) throw new ArgumentNullException(nameof(assembly));
            if (string.IsNullOrEmpty(resourceName)) throw new ArgumentNullException(nameof(resourceName));

            using (var stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException($"Embedded BudouX model resource not found: {resourceName}");
                }
                return LoadFromStream(stream);
            }
        }

        public static BudouxSegmenter LoadFromStream(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true))
            {
                return LoadFromText(reader.ReadToEnd());
            }
        }

        public static BudouxSegmenter LoadFromText(string modelText)
        {
            var tables = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            long totalWeight = 0;
            int entryCount = 0;

            if (!string.IsNullOrEmpty(modelText))
            {
                string[] lines = modelText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (i == 0 && line.Length > 0 && line[0] == '\ufeff')
                    {
                        line = line.Substring(1);
                    }
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (line[0] == '#') continue;

                    string[] parts = line.Split('\t');
                    if (parts.Length != 3) continue;

                    string group = parts[0].Trim();
                    string feature = parts[1];
                    if (!int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int weight))
                    {
                        continue;
                    }

                    if (!tables.TryGetValue(group, out var dict))
                    {
                        dict = new Dictionary<string, int>(StringComparer.Ordinal);
                        tables[group] = dict;
                    }
                    dict[feature] = weight;
                    totalWeight += weight;
                    entryCount++;
                }
            }

            double baseScore = -0.5 * totalWeight;
            return new BudouxSegmenter(tables, baseScore, entryCount);
        }

        public static List<string> ParseNoBreakWords(string text)
        {
            var words = new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                return words;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim('\ufeff').Trim();
                if (string.IsNullOrEmpty(line) || line[0] == '#')
                {
                    continue;
                }
                if (seen.Add(line))
                {
                    words.Add(line);
                }
            }

            return words;
        }

        public static bool IsLineHeadForbidden(char c)
        {
            return LineHeadForbiddenChars.IndexOf(c) >= 0;
        }

        public static bool IsLineEndForbidden(char c)
        {
            return LineEndForbiddenChars.IndexOf(c) >= 0;
        }

        public static bool IsAsciiIdentifierChar(char c)
        {
            return (c >= 'A' && c <= 'Z')
                || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9')
                || c == '_'
                || c == '$'
                || c == '#'
                || c == '@'
                || c == '.'
                || c == '-';
        }

        public bool[] GetBoundaries(string plainText, IReadOnlyList<string> noBreakWords = null)
        {
            if (string.IsNullOrEmpty(plainText))
            {
                return Array.Empty<bool>();
            }

            int n = plainText.Length;
            var boundaries = new bool[n];
            if (n <= 1)
            {
                return boundaries;
            }

            for (int i = 1; i < n; i++)
            {
                double score = _baseScore;
                if (i > 2 && _uw1.TryGetValue(plainText.Substring(i - 3, 1), out int w1)) score += w1;
                if (i > 1 && _uw2.TryGetValue(plainText.Substring(i - 2, 1), out int w2)) score += w2;
                if (_uw3.TryGetValue(plainText.Substring(i - 1, 1), out int w3)) score += w3;
                if (_uw4.TryGetValue(plainText.Substring(i, 1), out int w4)) score += w4;
                if (i + 1 < n && _uw5.TryGetValue(plainText.Substring(i + 1, 1), out int w5)) score += w5;
                if (i + 2 < n && _uw6.TryGetValue(plainText.Substring(i + 2, 1), out int w6)) score += w6;

                if (i > 1 && _bw1.TryGetValue(plainText.Substring(i - 2, 2), out int b1)) score += b1;
                if (_bw2.TryGetValue(plainText.Substring(i - 1, 2), out int b2)) score += b2;
                if (i + 1 < n && _bw3.TryGetValue(plainText.Substring(i, 2), out int b3)) score += b3;

                if (i > 2 && _tw1.TryGetValue(plainText.Substring(i - 3, 3), out int t1)) score += t1;
                if (i > 1 && _tw2.TryGetValue(plainText.Substring(i - 2, 3), out int t2)) score += t2;
                if (i + 1 < n && _tw3.TryGetValue(plainText.Substring(i - 1, 3), out int t3)) score += t3;
                if (i + 2 < n && _tw4.TryGetValue(plainText.Substring(i, 3), out int t4)) score += t4;

                if (score > 0.0)
                {
                    boundaries[i] = true;
                }
            }

            if (noBreakWords != null && noBreakWords.Count > 0)
            {
                for (int wIdx = 0; wIdx < noBreakWords.Count; wIdx++)
                {
                    string word = noBreakWords[wIdx];
                    if (string.IsNullOrEmpty(word) || word.Length < 2) continue;

                    int searchFrom = 0;
                    while (searchFrom <= n - word.Length)
                    {
                        int hit = plainText.IndexOf(word, searchFrom, StringComparison.Ordinal);
                        if (hit < 0) break;

                        int end = hit + word.Length;
                        for (int k = hit + 1; k < end; k++)
                        {
                            boundaries[k] = false;
                        }
                        searchFrom = hit + 1;
                    }
                }
            }

            for (int i = 1; i < n; i++)
            {
                char prev = plainText[i - 1];
                char curr = plainText[i];

                if (IsAsciiIdentifierChar(prev) && IsAsciiIdentifierChar(curr))
                {
                    boundaries[i] = false;
                }
                else if (IsLineHeadForbidden(curr) || IsLineEndForbidden(prev))
                {
                    boundaries[i] = false;
                }
            }

            return boundaries;
        }

        public List<string> Segment(string plainText, IReadOnlyList<string> noBreakWords = null)
        {
            var chunks = new List<string>();
            if (string.IsNullOrEmpty(plainText))
            {
                return chunks;
            }

            bool[] boundaries = GetBoundaries(plainText, noBreakWords);
            int start = 0;
            for (int i = 1; i < plainText.Length; i++)
            {
                if (boundaries[i])
                {
                    chunks.Add(plainText.Substring(start, i - start));
                    start = i;
                }
            }
            chunks.Add(plainText.Substring(start));
            return chunks;
        }
    }

    public sealed class WrapResult
    {
        public string WrappedText { get; }
        public int[] PlainIndexMap { get; }
        public int InsertedBreakCount { get; }

        public WrapResult(string wrappedText, int[] plainIndexMap, int insertedBreakCount)
        {
            WrappedText = wrappedText;
            PlainIndexMap = plainIndexMap;
            InsertedBreakCount = insertedBreakCount;
        }
    }

    public static class JapaneseLineWrapper
    {
        private struct TagToken
        {
            public string Text;
            public bool IsClosingTag;
            public bool IsLineBreakTag;
        }

        public static WrapResult WrapWithIndexMap(
            string text,
            Func<char, float> measureCharWidth,
            float maxLineWidth,
            float emWidth,
            float maxGapChars,
            BudouxSegmenter segmenter,
            IReadOnlyList<string> noBreakWords = null)
        {
            if (string.IsNullOrEmpty(text) || measureCharWidth == null || segmenter == null || maxLineWidth <= 0f)
            {
                int len = text == null ? 0 : CountPlainChars(text);
                return new WrapResult(text ?? string.Empty, BuildIdentityMap(len), 0);
            }

            Tokenize(text, out var plainChars, out var tagBuckets, out var explicitBreakBefore);

            int n = plainChars.Count;
            if (n <= 1)
            {
                return new WrapResult(text, BuildIdentityMap(n), 0);
            }

            float safeEm = emWidth > 0f ? emWidth : 1f;
            float clampedGapChars = maxGapChars > 0f ? maxGapChars : 4.0f;
            float maxGapWidth = clampedGapChars * safeEm;

            bool[] boundaries = BuildParagraphBoundaries(plainChars, explicitBreakBefore, segmenter, noBreakWords);

            var charWidths = new float[n];
            for (int i = 0; i < n; i++)
            {
                char c = plainChars[i];
                charWidths[i] = (c == '\n' || c == '\r') ? 0f : Math.Max(0f, measureCharWidth(c));
            }

            var insertBreakBefore = new bool[n];
            int lineStart = 0;
            float lineWidth = 0f;
            int idx = 0;

            while (idx < n)
            {
                if (idx > lineStart && explicitBreakBefore[idx])
                {
                    lineStart = idx;
                    lineWidth = 0f;
                }

                if (plainChars[idx] == '\n')
                {
                    idx++;
                    lineStart = idx;
                    lineWidth = 0f;
                    continue;
                }

                float cw = charWidths[idx];
                if (idx > lineStart && lineWidth + cw > maxLineWidth)
                {
                    int chosen = ChooseBreakIndex(
                        plainChars,
                        charWidths,
                        boundaries,
                        lineStart,
                        idx,
                        lineWidth,
                        maxLineWidth,
                        maxGapWidth);

                    if (chosen > lineStart && chosen <= idx)
                    {
                        insertBreakBefore[chosen] = true;
                        lineStart = chosen;
                        lineWidth = 0f;
                        idx = chosen;
                        continue;
                    }
                }

                lineWidth += cw;
                idx++;
            }

            var sb = new StringBuilder(text.Length + 16);
            var plainIndexMap = new int[n + 1];
            int insertedBreaks = 0;

            for (int i = 0; i < n; i++)
            {
                var tags = tagBuckets[i];
                if (tags != null)
                {
                    for (int t = 0; t < tags.Count; t++)
                    {
                        if (tags[t].IsClosingTag)
                        {
                            sb.Append(tags[t].Text);
                        }
                    }
                }

                if (insertBreakBefore[i] && !explicitBreakBefore[i] && !(i > 0 && plainChars[i - 1] == '\n'))
                {
                    sb.Append('\n');
                    insertedBreaks++;
                }

                if (tags != null)
                {
                    for (int t = 0; t < tags.Count; t++)
                    {
                        if (!tags[t].IsClosingTag)
                        {
                            sb.Append(tags[t].Text);
                        }
                    }
                }

                plainIndexMap[i] = i + insertedBreaks;
                sb.Append(plainChars[i]);
            }

            var trailingTags = tagBuckets[n];
            if (trailingTags != null)
            {
                for (int t = 0; t < trailingTags.Count; t++)
                {
                    sb.Append(trailingTags[t].Text);
                }
            }

            plainIndexMap[n] = n + insertedBreaks;
            return new WrapResult(sb.ToString(), plainIndexMap, insertedBreaks);
        }

        public static Dictionary<int, T> RemapEventDict<T>(Dictionary<int, T> eventDict, int[] plainIndexMap)
        {
            if (eventDict == null || eventDict.Count == 0 || plainIndexMap == null || plainIndexMap.Length == 0)
            {
                return eventDict;
            }

            int lastIndex = plainIndexMap.Length - 1;
            int totalDelta = plainIndexMap[lastIndex] - lastIndex;
            if (totalDelta == 0)
            {
                return eventDict;
            }

            var remapped = new List<KeyValuePair<int, T>>(eventDict.Count);
            foreach (var kv in eventDict)
            {
                int newKey;
                if (kv.Key < 0)
                {
                    newKey = kv.Key;
                }
                else if (kv.Key < plainIndexMap.Length)
                {
                    newKey = plainIndexMap[kv.Key];
                }
                else
                {
                    newKey = kv.Key + totalDelta;
                }
                remapped.Add(new KeyValuePair<int, T>(newKey, kv.Value));
            }

            eventDict.Clear();
            for (int i = 0; i < remapped.Count; i++)
            {
                eventDict[remapped[i].Key] = remapped[i].Value;
            }
            return eventDict;
        }

        private static bool[] BuildParagraphBoundaries(
            List<char> plainChars,
            bool[] explicitBreakBefore,
            BudouxSegmenter segmenter,
            IReadOnlyList<string> noBreakWords)
        {
            int n = plainChars.Count;
            var result = new bool[n];
            var sb = new StringBuilder();
            int paraStart = 0;

            for (int i = 0; i <= n; i++)
            {
                bool isEnd = i == n;
                bool isExplicitTag = !isEnd && explicitBreakBefore[i];
                bool isNewline = !isEnd && plainChars[i] == '\n';

                if (isEnd || isExplicitTag || isNewline)
                {
                    if (sb.Length > 1)
                    {
                        bool[] paraBounds = segmenter.GetBoundaries(sb.ToString(), noBreakWords);
                        for (int k = 1; k < paraBounds.Length; k++)
                        {
                            result[paraStart + k] = paraBounds[k];
                        }
                    }
                    sb.Length = 0;

                    if (isExplicitTag)
                    {
                        paraStart = i;
                        sb.Append(plainChars[i]);
                    }
                    else if (isNewline)
                    {
                        paraStart = i + 1;
                    }
                }
                else
                {
                    sb.Append(plainChars[i]);
                }
            }

            return result;
        }

        private static int ChooseBreakIndex(
            List<char> plainChars,
            float[] charWidths,
            bool[] boundaries,
            int lineStart,
            int overflowIndex,
            float lineWidth,
            float maxLineWidth,
            float maxGapWidth)
        {
            // 1. Prefer rightmost BudouX boundary within maxGapWidth
            float widthAtK = lineWidth;
            for (int k = overflowIndex; k > lineStart; k--)
            {
                if (k < overflowIndex)
                {
                    widthAtK -= charWidths[k];
                }

                if (boundaries[k])
                {
                    float gap = maxLineWidth - widthAtK;
                    if (gap <= maxGapWidth)
                    {
                        return k;
                    }
                    break;
                }
            }

            // 2. Kinsoku fallback avoiding ASCII identifier splits
            for (int k = overflowIndex; k > lineStart; k--)
            {
                char prev = plainChars[k - 1];
                char curr = plainChars[k];
                if (!BudouxSegmenter.IsLineHeadForbidden(curr) &&
                    !BudouxSegmenter.IsLineEndForbidden(prev) &&
                    !(BudouxSegmenter.IsAsciiIdentifierChar(prev) && BudouxSegmenter.IsAsciiIdentifierChar(curr)))
                {
                    return k;
                }
            }

            // 3. Kinsoku fallback allowing ASCII identifier splits (e.g. very long tokens)
            for (int k = overflowIndex; k > lineStart; k--)
            {
                char prev = plainChars[k - 1];
                char curr = plainChars[k];
                if (!BudouxSegmenter.IsLineHeadForbidden(curr) &&
                    !BudouxSegmenter.IsLineEndForbidden(prev))
                {
                    return k;
                }
            }

            // 4. Last resort: break right before overflowing character
            return overflowIndex;
        }

        private static void Tokenize(
            string text,
            out List<char> plainChars,
            out List<List<TagToken>> tagBuckets,
            out bool[] explicitBreakBefore)
        {
            plainChars = new List<char>(text.Length);
            tagBuckets = new List<List<TagToken>>();
            var breakIndices = new List<int>();
            var pendingTags = new List<TagToken>();

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<')
                {
                    int close = FindClosingTagBracket(text, i + 1);
                    if (close > i + 1)
                    {
                        string tagText = text.Substring(i, close - i + 1);
                        bool isClosing = tagText.Length >= 3 && tagText[1] == '/';
                        bool isBreak = IsBreakTag(tagText);
                        if (isBreak && plainChars.Count > 0)
                        {
                            breakIndices.Add(plainChars.Count);
                        }
                        pendingTags.Add(new TagToken
                        {
                            Text = tagText,
                            IsClosingTag = isClosing,
                            IsLineBreakTag = isBreak
                        });
                        i = close;
                        continue;
                    }
                }

                tagBuckets.Add(pendingTags.Count > 0 ? pendingTags : null);
                if (pendingTags.Count > 0)
                {
                    pendingTags = new List<TagToken>();
                }
                plainChars.Add(c);
            }

            tagBuckets.Add(pendingTags.Count > 0 ? pendingTags : null);

            explicitBreakBefore = new bool[plainChars.Count];
            for (int i = 0; i < breakIndices.Count; i++)
            {
                int idx = breakIndices[i];
                if (idx >= 0 && idx < explicitBreakBefore.Length)
                {
                    explicitBreakBefore[idx] = true;
                }
            }
        }

        private static int FindClosingTagBracket(string text, int start)
        {
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '>') return i;
                if (c == '<' || c == '\n' || c == '\r') return -1;
            }
            return -1;
        }

        private static bool IsBreakTag(string tagText)
        {
            if (tagText.Length < 4 || tagText.Length > 8) return false;
            string inner = tagText.Substring(1, tagText.Length - 2).Trim();
            if (inner.EndsWith("/", StringComparison.Ordinal))
            {
                inner = inner.Substring(0, inner.Length - 1).Trim();
            }
            return string.Equals(inner, "br", StringComparison.OrdinalIgnoreCase);
        }

        private static int CountPlainChars(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '<')
                {
                    int close = FindClosingTagBracket(text, i + 1);
                    if (close > i + 1)
                    {
                        i = close;
                        continue;
                    }
                }
                count++;
            }
            return count;
        }

        private static int[] BuildIdentityMap(int plainLength)
        {
            var map = new int[plainLength + 1];
            for (int i = 0; i <= plainLength; i++)
            {
                map[i] = i;
            }
            return map;
        }
    }
}
