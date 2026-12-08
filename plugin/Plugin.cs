using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhosLilaJP
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.whoslila.jp";
        public const string PluginName = "WhosLilaJP";
        public const string PluginVersion = "0.2.3";

        internal static ConfigEntry<bool> ConfigEnableBudouXWrap;
        internal static ConfigEntry<float> ConfigBudouXMaxGapChars;

        private static ManualLogSource _log;
        private static string _jaScriptText;
        private static TextAsset _jaTextAsset;
        private static TMP_FontAsset _jaFont;
        private static string _jaFontSource = "none";
        private static readonly HashSet<int> _patchedFontIds = new HashSet<int>();
        private static bool _globalFallbackPatched;
        private static bool _loggedTextReplace;
        private static readonly Dictionary<int, TextFitDefaults> _textFitDefaults = new Dictionary<int, TextFitDefaults>();

        private static readonly HashSet<string> _excludedLocalizerHeaders = new HashSet<string>(StringComparer.Ordinal)
        {
            "MissingPerson",
            "TanyaKennedyMissing",
            "BasicEmotions",
            "HappyNote",
            "SadNote",
            "AngryNote",
            "WowNote",
            "EwNote",
            "FearNote"
        };

        private static readonly HashSet<string> _singleLineFitHeaders = new HashSet<string>(StringComparer.Ordinal)
        {
            "Overwrite",
            "AreYouSure"
        };

        private struct TextFitDefaults
        {
            public float FontSize;
            public bool AutoSizing;
            public float FontSizeMin;
            public float FontSizeMax;
            public bool WordWrapping;
        }

        private void Awake()
        {
            _log = Logger;

            try
            {
                string pluginDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string scriptPath = Path.Combine(pluginDir, "Script_JA.txt");

                if (!File.Exists(scriptPath))
                {
                    _log.LogError($"Script_JA.txt not found at: {scriptPath}. Plugin will stay idle.");
                    return;
                }

                _jaScriptText = File.ReadAllText(scriptPath, Encoding.UTF8);
                _log.LogInfo($"Loaded Script_JA.txt ({_jaScriptText.Length} chars) from: {scriptPath}");

                ConfigEnableBudouXWrap = Config.Bind(
                    "Typography",
                    "EnableBudouXWrap",
                    true,
                    "日本語の会話・UIテキストを文節（BudouX）で自動改行するかどうか"
                );
                ConfigBudouXMaxGapChars = Config.Bind(
                    "Typography",
                    "BudouXMaxGapChars",
                    4.0f,
                    "文節改行で行末に許容する最大空白文字数（全角文字換算、1.0〜12.0）"
                );
                BudouxManager.Initialize(pluginDir, _log);

                SceneManager.sceneLoaded += OnSceneLoaded;
                Harmony.CreateAndPatchAll(typeof(Patches), PluginGuid);
                _log.LogInfo("Harmony patches applied successfully.");
            }
            catch (Exception ex)
            {
                _log.LogError($"Failed to initialize WhosLilaJP: {ex}");
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureJapaneseFont();
        }

        internal static TextAsset GetOrCreateJaTextAsset()
        {
            if (_jaTextAsset == null && !string.IsNullOrEmpty(_jaScriptText))
            {
                _jaTextAsset = new TextAsset(_jaScriptText);
                _jaTextAsset.name = "Script_JA";
                _jaTextAsset.hideFlags = HideFlags.HideAndDontSave;
            }
            return _jaTextAsset;
        }

        internal static int CurrentJapaneseFontId => _jaFont != null ? _jaFont.GetInstanceID() : 0;

        internal static void EnsureJapaneseFont()
        {
            try
            {
                if (_jaFont == null)
                {
                    TMP_FontAsset[] allTmpFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                    foreach (TMP_FontAsset f in allTmpFonts)
                    {
                        if (f != null && f.name == "GnuUnifontFull-Pm9P SDF")
                        {
                            _jaFont = f;
                            _jaFontSource = "Embedded TMP_FontAsset (GnuUnifontFull-Pm9P SDF)";
                            break;
                        }
                    }

                    if (_jaFont == null)
                    {
                        Font[] allFonts = Resources.FindObjectsOfTypeAll<Font>();
                        foreach (Font src in allFonts)
                        {
                            if (src != null && src.name == "GnuUnifontFull-Pm9P")
                            {
                                _jaFont = TMP_FontAsset.CreateFontAsset(src);
                                _jaFont.name = "WhosLilaJP_GnuUnifont_Dynamic";
                                _jaFont.hideFlags = HideFlags.HideAndDontSave;
                                _jaFontSource = "Created from embedded Font (GnuUnifontFull-Pm9P)";
                                break;
                            }
                        }
                    }

                    if (_jaFont == null)
                    {
                        Font osFont = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "MS Gothic" }, 32);
                        if (osFont != null)
                        {
                            _jaFont = TMP_FontAsset.CreateFontAsset(osFont);
                            _jaFont.name = "WhosLilaJP_OSFont_Dynamic";
                            _jaFont.hideFlags = HideFlags.HideAndDontSave;
                            _jaFontSource = $"Created from OS Font ({osFont.name})";
                        }
                    }

                    if (_jaFont == null)
                    {
                        _log.LogWarning("Could not locate or create any Japanese TMP_FontAsset yet.");
                        return;
                    }

                    _log.LogInfo($"Japanese fallback font ready: {_jaFontSource}");
                    BudouxManager.ClearMeasureCache();
                }

                if (!_globalFallbackPatched && TMP_Settings.instance != null)
                {
                    List<TMP_FontAsset> globalFallbacks = TMP_Settings.fallbackFontAssets;
                    if (globalFallbacks == null)
                    {
                        FieldInfo field = typeof(TMP_Settings).GetField("m_fallbackFontAssets", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (field != null)
                        {
                            globalFallbacks = new List<TMP_FontAsset>();
                            field.SetValue(TMP_Settings.instance, globalFallbacks);
                        }
                    }

                    if (globalFallbacks != null && !globalFallbacks.Contains(_jaFont))
                    {
                        globalFallbacks.Add(_jaFont);
                        _log.LogInfo("Added Japanese font to TMP_Settings.fallbackFontAssets.");
                    }
                    _globalFallbackPatched = true;
                }

                TMP_FontAsset[] loadedFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                foreach (TMP_FontAsset font in loadedFonts)
                {
                    if (font == null || font == _jaFont)
                    {
                        continue;
                    }

                    int id = font.GetInstanceID();
                    if (_patchedFontIds.Contains(id))
                    {
                        continue;
                    }

                    if (font.fallbackFontAssetTable == null)
                    {
                        font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    }

                    if (!font.fallbackFontAssetTable.Contains(_jaFont))
                    {
                        font.fallbackFontAssetTable.Add(_jaFont);
                        BudouxManager.ClearMeasureCache();
                    }
                    _patchedFontIds.Add(id);
                }
            }
            catch (Exception ex)
            {
                _log.LogError($"EnsureJapaneseFont failed: {ex}");
            }
        }

        private static bool ResetTextToDefaults(TMP_Text tmp, bool forceSingleLine, out TextFitDefaults defaults)
        {
            defaults = default;
            if (tmp == null)
            {
                return false;
            }

            Rect rect = tmp.rectTransform != null ? tmp.rectTransform.rect : Rect.zero;
            if (rect.width <= 10f || rect.height <= 10f)
            {
                return false;
            }

            int id = tmp.GetInstanceID();
            if (!_textFitDefaults.TryGetValue(id, out defaults))
            {
                defaults = new TextFitDefaults
                {
                    FontSize = tmp.fontSize,
                    AutoSizing = tmp.enableAutoSizing,
                    FontSizeMin = tmp.fontSizeMin,
                    FontSizeMax = tmp.fontSizeMax,
                    WordWrapping = tmp.enableWordWrapping
                };
                _textFitDefaults[id] = defaults;
            }

            tmp.enableAutoSizing = false;
            tmp.fontSize = defaults.FontSize;
            tmp.enableWordWrapping = forceSingleLine ? false : defaults.WordWrapping;
            return true;
        }

        internal static void FitTextToRect(TMP_Text tmp, string textToMeasure, float minRatio, bool forceSingleLine)
        {
            if (tmp == null || string.IsNullOrEmpty(textToMeasure))
            {
                return;
            }

            if (!ResetTextToDefaults(tmp, forceSingleLine, out TextFitDefaults defaults))
            {
                return;
            }

            Rect rect = tmp.rectTransform.rect;
            Vector2 pref = tmp.GetPreferredValues(textToMeasure, rect.width, rect.height);
            bool overflows = forceSingleLine
                ? (pref.x > rect.width - 2f || pref.y > rect.height - 1f)
                : (pref.y > rect.height - 1f || (!defaults.WordWrapping && pref.x > rect.width - 1f));

            if (overflows)
            {
                tmp.enableWordWrapping = forceSingleLine ? false : defaults.WordWrapping;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMax = defaults.FontSize;
                tmp.fontSizeMin = Mathf.Max(8f, defaults.FontSize * minRatio);
            }
            else
            {
                tmp.enableAutoSizing = defaults.AutoSizing;
                tmp.fontSize = defaults.FontSize;
                tmp.fontSizeMin = defaults.FontSizeMin;
                tmp.fontSizeMax = defaults.FontSizeMax;
                tmp.enableWordWrapping = defaults.WordWrapping;
            }
        }

        internal static string WrapAndFitText(TMP_Text tmp, string rawText, float minRatio, bool forceSingleLine, bool allowBudouX)
        {
            if (tmp == null || string.IsNullOrEmpty(rawText))
            {
                return rawText;
            }

            EnsureJapaneseFont();
            if (!ResetTextToDefaults(tmp, forceSingleLine, out TextFitDefaults defaults))
            {
                return rawText;
            }

            string finalText = rawText;
            if (allowBudouX
                && !forceSingleLine
                && defaults.WordWrapping
                && ConfigEnableBudouXWrap != null
                && ConfigEnableBudouXWrap.Value
                && BudouxManager.TryWrapForTmp(rawText, tmp, out WrapResult wrapResult))
            {
                finalText = wrapResult.WrappedText;
            }

            FitTextToRect(tmp, finalText, minRatio, forceSingleLine);
            return finalText;
        }

        private static class Patches
        {
            [HarmonyPatch(typeof(UniversalLocalizer), "ApplyAsset")]
            [HarmonyPrefix]
            private static void UniversalLocalizer_ApplyAsset_Prefix(LocalizationAsset asset)
            {
                EnsureJapaneseFont();

                if (asset == null || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                if (asset.Language == Language.English)
                {
                    TextAsset jaAsset = GetOrCreateJaTextAsset();
                    if (jaAsset != null && asset.TextAsset != jaAsset)
                    {
                        asset.TextAsset = jaAsset;
                        if (!_loggedTextReplace)
                        {
                            _log.LogInfo("Replaced English LocalizationAsset.TextAsset with Script_JA.");
                            _loggedTextReplace = true;
                        }
                    }
                }
            }

            [HarmonyPatch(typeof(DialogParser), "Init")]
            [HarmonyPrefix]
            private static void DialogParser_Init_Prefix(DialogParser __instance)
            {
                EnsureJapaneseFont();

                if (__instance == null || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                if (__instance.textAsset != null && __instance.textAsset.name == "Script_EN")
                {
                    TextAsset jaAsset = GetOrCreateJaTextAsset();
                    if (jaAsset != null)
                    {
                        __instance.textAsset = jaAsset;
                        if (!_loggedTextReplace)
                        {
                            _log.LogInfo("Replaced DialogParser.textAsset (Script_EN) with Script_JA.");
                            _loggedTextReplace = true;
                        }
                    }
                }
            }

            [HarmonyPatch(typeof(TextLocalizer), "UpdateScript")]
            [HarmonyPrefix]
            private static void TextLocalizer_UpdateScript_Prefix()
            {
                EnsureJapaneseFont();
            }

            [HarmonyPatch(typeof(TextLocalizer), "UpdateScript")]
            [HarmonyPostfix]
            private static void TextLocalizer_UpdateScript_Postfix(TextLocalizer __instance)
            {
                if (UniversalLocalizer.currentLanguage != Language.English || __instance == null || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                try
                {
                    TMP_Text tmp = Traverse.Create(__instance).Field("text").GetValue<TMP_Text>();
                    string header = Traverse.Create(__instance).Field("Header").GetValue<string>() ?? string.Empty;
                    if (tmp == null || _excludedLocalizerHeaders.Contains(header))
                    {
                        return;
                    }

                    bool singleLine = _singleLineFitHeaders.Contains(header);
                    string wrapped = WrapAndFitText(tmp, tmp.text, singleLine ? 0.40f : 0.55f, singleLine, !singleLine);
                    if (wrapped != tmp.text)
                    {
                        tmp.text = wrapped;
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError($"TextLocalizer_UpdateScript_Postfix failed: {ex}");
                }
            }

            [HarmonyPatch(typeof(TextManager), "IPrint")]
            [HarmonyPrefix]
            private static void TextManager_IPrint_Prefix(TextManager __instance, ref Line text)
            {
                if (UniversalLocalizer.currentLanguage != Language.English || __instance == null || text == null || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                if (text.answer != null || text.customMethod != null || text.Sound != null || text.ToHeader != null)
                {
                    return;
                }

                try
                {
                    TextMeshProUGUI ugui = Traverse.Create(__instance).Field("ugui").GetValue<TextMeshProUGUI>();
                    if (ugui != null && !string.IsNullOrEmpty(text.line))
                    {
                        string wrapped = WrapAndFitText(ugui, text.line, 0.65f, false, true);
                        if (!ReferenceEquals(wrapped, text.line) && wrapped != text.line)
                        {
                            text = new Line
                            {
                                line = wrapped,
                                name = text.name,
                                answer = text.answer,
                                customMethod = text.customMethod,
                                ToHeader = text.ToHeader,
                                Sound = text.Sound
                            };
                        }
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError($"TextManager_IPrint_Prefix failed: {ex}");
                }
            }

            [HarmonyPatch(typeof(TextManager), "TypeSound")]
            [HarmonyPrefix]
            private static bool TextManager_TypeSound_Prefix(char c)
            {
                return c != '\n' && c != '\r';
            }

            [HarmonyPatch(typeof(AnswerManager), "Answer")]
            [HarmonyPrefix]
            private static void AnswerManager_Answer_Prefix(AnswerManager __instance, ref string option)
            {
                if (UniversalLocalizer.currentLanguage != Language.English || __instance == null || string.IsNullOrEmpty(option) || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                try
                {
                    TextMeshProUGUI ugui = Traverse.Create(__instance).Field("ugui").GetValue<TextMeshProUGUI>();
                    if (ugui != null)
                    {
                        string wrapped = WrapAndFitText(ugui, option, 0.65f, false, true);
                        if (!string.IsNullOrEmpty(wrapped))
                        {
                            option = wrapped;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError($"AnswerManager_Answer_Prefix failed: {ex}");
                }
            }

            [HarmonyPatch(typeof(TaskVisualizer), "UpdateUGUI")]
            [HarmonyPostfix]
            private static void TaskVisualizer_UpdateUGUI_Postfix(TaskVisualizer __instance)
            {
                if (UniversalLocalizer.currentLanguage != Language.English || __instance == null || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                try
                {
                    TextMeshProUGUI ugui = Traverse.Create(__instance).Field("uGUI").GetValue<TextMeshProUGUI>();
                    if (ugui != null && !string.IsNullOrEmpty(ugui.text))
                    {
                        string wrapped = WrapAndFitText(ugui, ugui.text, 0.65f, false, true);
                        if (wrapped != ugui.text)
                        {
                            ugui.text = wrapped;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError($"TaskVisualizer_UpdateUGUI_Postfix failed: {ex}");
                }
            }

            [HarmonyPatch(typeof(TextManager), "HandleName")]
            [HarmonyPostfix]
            private static void TextManager_HandleName_Postfix(TextManager __instance)
            {
                if (UniversalLocalizer.currentLanguage != Language.English || __instance == null || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                try
                {
                    TextMeshProUGUI uName = Traverse.Create(__instance).Field("u_name").GetValue<TextMeshProUGUI>();
                    if (uName != null && !string.IsNullOrEmpty(uName.text))
                    {
                        FitTextToRect(uName, uName.text, 0.60f, true);
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError($"TextManager_HandleName_Postfix failed: {ex}");
                }
            }

            [HarmonyPatch(typeof(CorruptedManager), "Ask")]
            [HarmonyPrefix]
            private static bool CorruptedManager_Ask_Prefix(CorruptedManager __instance, string question)
            {
                if (UniversalLocalizer.currentLanguage != Language.English || string.IsNullOrEmpty(_jaScriptText))
                {
                    return true;
                }

                try
                {
                    TMP_InputField input = Traverse.Create(__instance).Field("inputField").GetValue<TMP_InputField>();
                    if (input != null && input.gameObject != null)
                    {
                        input.gameObject.SetActive(false);
                    }

                    ComponentHolder holder = Traverse.Create(__instance).Field("componentHolder").GetValue<ComponentHolder>();
                    if (holder == null || holder.textManager == null)
                    {
                        return true;
                    }

                    string[] lines = GetCorruptedAnswerLines(question, out bool recognized);
                    holder.textManager.Print(lines);

                    if (recognized)
                    {
                        PlayerPrefs.SetInt("Asked", 1);
                        PlayerPrefs.Save();
                    }

                    return false;
                }
                catch (Exception ex)
                {
                    _log.LogError($"CorruptedManager_Ask_Prefix failed: {ex}");
                    return true;
                }
            }
        }

        private static string[] GetCorruptedAnswerLines(string rawQuestion, out bool recognized)
        {
            string q = (rawQuestion ?? string.Empty).Trim();
            string upper = q.ToUpperInvariant();
            string normJa = q
                .Replace("？", "")
                .Replace("?", "")
                .Replace("！", "")
                .Replace("!", "")
                .Replace(" ", "")
                .Replace("　", "");

            recognized = true;

            if (upper == "WHO'S LILA?" || upper == "WHO IS LILA?" || upper == "WHO IS LILA" || upper == "WHO'S LILA" || upper == "WHOSLILA"
                || ((normJa.Contains("リラ") || normJa.Contains("ライラ")) && (normJa.Contains("誰") || normJa.Contains("だれ") || normJa.Contains("何者"))))
            {
                return new[] { "リラとは、「リラとは誰か」という謎そのものだ" };
            }

            if (upper == "WHO ARE YOU?" || upper == "WHO ARE YOU"
                || normJa == "あなたは誰" || normJa == "お前は誰" || normJa == "あんたは誰" || normJa == "君は誰" || normJa == "誰")
            {
                return new[]
                {
                    "私は……",
                    "打ち捨てられたフィルムのリール",
                    "あなたが私に意識を向けている限り、私は存在する",
                    "……怖くてたまらない"
                };
            }

            if (upper == "WHO'S YU?" || upper == "WHO IS YU?" || upper == "WHO IS DETECTIVE YU?" || upper == "WHO'S DETECTIVE YU?"
                || (normJa.Contains("ユウ") && (normJa.Contains("誰") || normJa.Contains("だれ") || normJa.Contains("何者"))))
            {
                return new[]
                {
                    "君の心は……",
                    "ある意味で、探偵のようなものだ"
                };
            }

            if (upper == "ARE YOU THE MACHINE?" || upper == "ARE YOU THE MACHINE"
                || normJa.Contains("機械") || normJa.Contains("マシン"))
            {
                return new[]
                {
                    "そうだ。",
                    "機械と私はひとつ――同じ存在だ"
                };
            }

            if (upper == "WHAT IS THIS PLACE?" || upper == "WHAT IS THIS PLACE"
                || upper == "WHERE AM I?" || upper == "WHERE AM I"
                || upper == "WHERE IS THIS?" || upper == "WHERE IS THIS"
                || normJa.Contains("ここはどこ") || normJa.Contains("この場所") || normJa.Contains("どこだここ"))
            {
                return new[]
                {
                    "ここは……",
                    "場所と呼べるようなところではない",
                    "思考の枠組みが崩れ落ちた先に辿り着く状態だ"
                };
            }

            if (upper == "1899" || normJa == "1899")
            {
                return new[]
                {
                    "時間ではなく……",
                    "むしろ、ある場所のことだ……",
                    "どちらも反転している――忘れるな"
                };
            }

            if (upper == "WHO'S THE STRANGER?" || upper == "WHO IS THE STRANGER?"
                || upper == "WHO IS THE STRANGER" || upper == "WHO'S THE STRANGER" || upper == "WHO IS STRANGER"
                || ((normJa.Contains("見知らぬ") || normJa.Contains("ストレンジャー")) && (normJa.Contains("誰") || normJa.Contains("だれ") || normJa.Contains("何者"))))
            {
                return new[]
                {
                    "あなたこそ、仮面を外すべきだ。",
                    "ほう、そうか？",
                    "もうその時だ。あなた以外の者は皆、変装を脱ぎ捨てた。",
                    "私は仮面などつけていない。",
                    "仮面がないだと？ 仮面がないだと！"
                };
            }

            if (upper == "DADDY?!" || normJa == "パパ" || normJa == "お父さん" || normJa == "父さん" || normJa == "ダディ")
            {
                return new[]
                {
                    "恥を知れ！",
                    "皇帝など変装したペテン師にすぎない！",
                    "やつの語る真実は、ただひとつの目的のためにある――お前を誤った道へ導くことだ",
                    "他の連中もみな同じだ"
                };
            }

            if (upper == "WHERE'S THE BODY?" || ((normJa.Contains("死体") || normJa.Contains("遺体")) && normJa.Contains("どこ")))
            {
                return new[]
                {
                    "彼の亡骸はその下に……",
                    "その手は、森の腹の底を掴んでいる"
                };
            }

            if (upper == "WHAT FOR?" || normJa.Contains("何のため") || normJa.Contains("なんのため"))
            {
                return new[]
                {
                    "彼女が問いそのものにすぎないのなら、そもそも気にする必要などあるだろうか？",
                    "見つけたものはすべて無駄だったと言うのか？",
                    "そうは思わない。花は枯れるために咲くのだから",
                    "頭の中で組み上げられる仮想の機械も同じことだ",
                    "いずれ完全に自らを消し去るためだけに作られる",
                    "儚い美しさ……"
                };
            }

            recognized = false;
            return new[] { "わからない……" };
        }
    }

    internal static class BudouxManager
    {
        private const string ModelResourceName = "WhosLilaJP.budoux-ja.model";
        private const string NoBreakWordsResourceName = "WhosLilaJP.no-break-words.txt";
        private const int MaxExternalFileBytes = 256 * 1024;
        private const int MaxMeasureCacheEntries = 16384;

        private struct CharMeasureKey : IEquatable<CharMeasureKey>
        {
            public readonly int FontId;
            public readonly int FallbackFontId;
            public readonly float FontSize;
            public readonly int FontStyle;
            public readonly float CharacterSpacing;
            public readonly char Ch;

            public CharMeasureKey(int fontId, int fallbackFontId, float fontSize, int fontStyle, float characterSpacing, char ch)
            {
                FontId = fontId;
                FallbackFontId = fallbackFontId;
                FontSize = fontSize;
                FontStyle = fontStyle;
                CharacterSpacing = characterSpacing;
                Ch = ch;
            }

            public bool Equals(CharMeasureKey other)
            {
                return FontId == other.FontId
                    && FallbackFontId == other.FallbackFontId
                    && FontStyle == other.FontStyle
                    && Ch == other.Ch
                    && FontSize.Equals(other.FontSize)
                    && CharacterSpacing.Equals(other.CharacterSpacing);
            }

            public override bool Equals(object obj)
            {
                return obj is CharMeasureKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = FontId;
                    h = (h * 397) ^ FallbackFontId;
                    h = (h * 397) ^ FontSize.GetHashCode();
                    h = (h * 397) ^ FontStyle;
                    h = (h * 397) ^ CharacterSpacing.GetHashCode();
                    h = (h * 397) ^ Ch;
                    return h;
                }
            }
        }

        private static BudouxSegmenter _segmenter;
        private static List<string> _noBreakWords = new List<string>();
        private static readonly Dictionary<CharMeasureKey, float> MeasureCache =
            new Dictionary<CharMeasureKey, float>();

        internal static bool IsReady => _segmenter != null;

        internal static void ClearMeasureCache()
        {
            MeasureCache.Clear();
        }

        internal static void Initialize(string pluginDir, ManualLogSource log)
        {
            _segmenter = null;
            _noBreakWords = new List<string>();
            MeasureCache.Clear();

            Assembly asm = typeof(Plugin).Assembly;
            try
            {
                _segmenter = BudouxSegmenter.LoadFromEmbeddedResource(asm, ModelResourceName);
            }
            catch (Exception ex)
            {
                log.LogError($"[BudouX] Failed loading embedded model '{ModelResourceName}': {ex.Message}");
                return;
            }

            var wordSet = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                using (Stream stream = asm.GetManifestResourceStream(NoBreakWordsResourceName))
                {
                    if (stream != null)
                    {
                        using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                        {
                            foreach (string w in BudouxSegmenter.ParseNoBreakWords(reader.ReadToEnd()))
                            {
                                if (wordSet.Add(w))
                                {
                                    _noBreakWords.Add(w);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning($"[BudouX] Failed loading embedded '{NoBreakWordsResourceName}': {ex.Message}");
            }

            string externalPath = string.IsNullOrEmpty(pluginDir)
                ? null
                : Path.Combine(pluginDir, "no-break-words.txt");
            if (!string.IsNullOrEmpty(externalPath) && File.Exists(externalPath))
            {
                try
                {
                    var info = new FileInfo(externalPath);
                    if (info.Length > MaxExternalFileBytes)
                    {
                        log.LogWarning($"[BudouX] External no-break-words.txt exceeds max size ({info.Length} bytes); ignoring.");
                    }
                    else
                    {
                        byte[] raw = File.ReadAllBytes(externalPath);
                        string content = new UTF8Encoding(false, true).GetString(raw);
                        List<string> externalWords = BudouxSegmenter.ParseNoBreakWords(content);
                        int added = 0;
                        foreach (string w in externalWords)
                        {
                            if (wordSet.Add(w))
                            {
                                _noBreakWords.Add(w);
                                added++;
                            }
                        }
                        log.LogInfo($"[BudouX] Loaded {added} additional external no-break words from '{externalPath}'.");
                    }
                }
                catch (Exception ex)
                {
                    log.LogWarning($"[BudouX] Failed reading external '{externalPath}' as strict UTF-8: {ex.Message}");
                }
            }

            log.LogInfo($"[BudouX] Initialized ({_segmenter.EntryCount} model entries, {_noBreakWords.Count} protected words).");
        }

        internal static bool ContainsCjk(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= '\u3040' && c <= '\u30FF') ||
                    (c >= '\u4E00' && c <= '\u9FFF') ||
                    (c >= '\u3400' && c <= '\u4DBF') ||
                    (c >= '\uFF66' && c <= '\uFF9F'))
                {
                    return true;
                }
            }
            return false;
        }

        internal static bool TryWrapForTmp(string text, TMP_Text tmp, out WrapResult result)
        {
            result = null;
            if (!IsReady || string.IsNullOrEmpty(text) || tmp == null || tmp.rectTransform == null)
            {
                return false;
            }
            if (!ContainsCjk(text))
            {
                return false;
            }

            float usableWidth = tmp.rectTransform.rect.width - tmp.margin.x - tmp.margin.z;
            if (float.IsNaN(usableWidth) || float.IsInfinity(usableWidth) || usableWidth <= 20f)
            {
                return false;
            }

            TMP_FontAsset fontAsset = tmp.font;
            int fontId = fontAsset != null ? fontAsset.GetInstanceID() : 0;
            int fallbackFontId = Plugin.CurrentJapaneseFontId;
            float fontSize = tmp.fontSize;
            int fontStyle = (int)tmp.fontStyle;
            float charSpacing = tmp.characterSpacing;

            float emWidth = MeasureCharCached(
                tmp, fontId, fallbackFontId, fontSize, fontStyle, charSpacing, 'あ',
                fallbackEm: fontSize > 0f ? fontSize : 24f);
            if (emWidth <= 0f)
            {
                emWidth = fontSize > 0f ? fontSize : 24f;
            }

            float rawGapChars = Plugin.ConfigBudouXMaxGapChars != null ? Plugin.ConfigBudouXMaxGapChars.Value : 4.0f;
            float maxGapChars = Mathf.Clamp(rawGapChars, 1.0f, 12.0f);
            result = JapaneseLineWrapper.WrapWithIndexMap(
                text,
                c => MeasureCharCached(tmp, fontId, fallbackFontId, fontSize, fontStyle, charSpacing, c, emWidth),
                usableWidth,
                emWidth,
                maxGapChars,
                _segmenter,
                _noBreakWords
            );
            return result != null && result.InsertedBreakCount > 0;
        }

        private static float MeasureCharCached(
            TMP_Text tmp,
            int fontId,
            int fallbackFontId,
            float fontSize,
            int fontStyle,
            float charSpacing,
            char c,
            float fallbackEm)
        {
            if (c == '\n' || c == '\r' || char.IsControl(c))
            {
                return 0f;
            }

            var key = new CharMeasureKey(fontId, fallbackFontId, fontSize, fontStyle, charSpacing, c);
            if (MeasureCache.TryGetValue(key, out float cached))
            {
                return cached;
            }

            float w = tmp.GetPreferredValues(c.ToString()).x;
            if ((c == ' ' || c == '\u3000') && w <= 0.01f)
            {
                float pair = tmp.GetPreferredValues("あ" + c + "あ").x - tmp.GetPreferredValues("ああ").x;
                w = pair > 0.01f ? pair : (c == '\u3000' ? fallbackEm : fallbackEm * 0.35f);
            }
            if (w < 0f || float.IsNaN(w) || float.IsInfinity(w))
            {
                w = fallbackEm;
            }

            if (MeasureCache.Count >= MaxMeasureCacheEntries)
            {
                MeasureCache.Clear();
            }
            MeasureCache[key] = w;
            return w;
        }
    }
}
