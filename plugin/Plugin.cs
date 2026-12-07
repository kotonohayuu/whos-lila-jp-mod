using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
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
        public const string PluginVersion = "0.2.2";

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
                    }
                    _patchedFontIds.Add(id);
                }
            }
            catch (Exception ex)
            {
                _log.LogError($"EnsureJapaneseFont failed: {ex}");
            }
        }

        internal static void FitTextToRect(TMP_Text tmp, string textToMeasure, float minRatio, bool forceSingleLine)
        {
            if (tmp == null || string.IsNullOrEmpty(textToMeasure))
            {
                return;
            }

            Rect rect = tmp.rectTransform != null ? tmp.rectTransform.rect : Rect.zero;
            if (rect.width <= 10f || rect.height <= 10f)
            {
                return;
            }

            int id = tmp.GetInstanceID();
            if (!_textFitDefaults.TryGetValue(id, out TextFitDefaults defaults))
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
                    FitTextToRect(tmp, tmp.text, singleLine ? 0.40f : 0.55f, singleLine);
                }
                catch (Exception ex)
                {
                    _log.LogError($"TextLocalizer_UpdateScript_Postfix failed: {ex}");
                }
            }

            [HarmonyPatch(typeof(TextManager), "IPrint")]
            [HarmonyPrefix]
            private static void TextManager_IPrint_Prefix(TextManager __instance, Line text)
            {
                if (UniversalLocalizer.currentLanguage != Language.English || __instance == null || text == null || string.IsNullOrEmpty(_jaScriptText))
                {
                    return;
                }

                try
                {
                    TextMeshProUGUI ugui = Traverse.Create(__instance).Field("ugui").GetValue<TextMeshProUGUI>();
                    if (ugui != null && !string.IsNullOrEmpty(text.line))
                    {
                        FitTextToRect(ugui, text.line, 0.65f, false);
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError($"TextManager_IPrint_Prefix failed: {ex}");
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
}
