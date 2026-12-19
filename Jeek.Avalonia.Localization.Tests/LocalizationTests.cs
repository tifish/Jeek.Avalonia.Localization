using System.Collections.Specialized;
using System.Globalization;
using System.Resources;
using System.Text;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Xunit;

namespace Jeek.Avalonia.Localization.Tests;

public class LocalizationTests
{
    private static Func<Stream> Utf8Stream(string content) =>
        () => new MemoryStream(Encoding.UTF8.GetBytes(content));

    [Fact]
    public void ValidateLanguage_Fallback_DoesNotReenterOrDoubleFire()
    {
        var reloadCount = 0;
        var eventCount = 0;
        object? lastSender = null;

        var localizer = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["en"] = () =>
                {
                    reloadCount++;
                    return new MemoryStream(
                        Encoding.UTF8.GetBytes("""{"Welcome":"Hello","en":"English","zh":"Chinese"}""")
                    );
                },
                ["zh"] = Utf8Stream("""{"Welcome":"你好","en":"英语","zh":"中文"}"""),
            }
        )
        {
            FallbackLanguage = "en",
        };
        localizer.LanguageChanged += (sender, _) =>
        {
            eventCount++;
            lastSender = sender;
        };

        localizer.Language = "en";
        localizer.Reload();
        reloadCount = 0;
        eventCount = 0;

        // Switching to an unsupported language resolves back to "en" (already loaded).
        localizer.Language = "fr-FR";
        Assert.Equal("en", localizer.Language);
        Assert.Equal(0, localizer.LanguageIndex);
        Assert.Equal(0, reloadCount);
        Assert.Equal(0, eventCount);

        // Switching to "zh" fires exactly once with sender == localizer.
        localizer.Language = "zh";
        Assert.Equal("zh", localizer.Language);
        Assert.Equal(1, localizer.LanguageIndex);
        Assert.Equal(1, eventCount);
        Assert.Same(localizer, lastSender);
    }

    [Fact]
    public void LazyLoading_WorksForLanguageIndexDisplayLanguagesAndSetter()
    {
        var localizer = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["zh"] = Utf8Stream("""{"en":"英语","zh":"中文"}"""),
                ["en"] = Utf8Stream("""{"en":"English","zh":"Chinese"}"""),
            }
        )
        {
            FallbackLanguage = "en",
            Language = "en",
        };

        // Languages should be sorted deterministically: ["en", "zh"].
        Assert.Equal(0, localizer.LanguageIndex);
        Assert.Equal(["English", "Chinese"], localizer.DisplayLanguages);
        Assert.Equal(2, localizer.AvailableLanguages.Count);
        Assert.Equal("en", localizer.AvailableLanguages[0].Code);
        Assert.Equal("English", localizer.AvailableLanguages[0].NativeName);

        // Setting LanguageIndex before any load should also work.
        var localizer2 = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["en"] = Utf8Stream("""{"Welcome":"Hello"}"""),
                ["zh"] = Utf8Stream("""{"Welcome":"你好"}"""),
            }
        )
        {
            FallbackLanguage = "en",
        };
        localizer2.LanguageIndex = 1;
        Assert.Equal("zh", localizer2.Language);
        Assert.Equal("你好", localizer2.Get("Welcome"));
    }

    [Fact]
    public void DisplayLanguages_UpdatesInPlaceWhenCountUnchanged()
    {
        var localizer = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["en"] = Utf8Stream("""{"en":"English","zh":"Chinese"}"""),
                ["zh"] = Utf8Stream("""{"en":"英语","zh":"中文"}"""),
            }
        )
        {
            FallbackLanguage = "en",
            Language = "en",
        };

        localizer.Reload();
        var actions = new List<NotifyCollectionChangedAction>();
        localizer.DisplayLanguages.CollectionChanged += (_, e) => actions.Add(e.Action);

        var changedProperties = new List<string?>();
        localizer.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

        localizer.Language = "zh";

        Assert.Equal(["英语", "中文"], localizer.DisplayLanguages);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
        Assert.Contains(NotifyCollectionChangedAction.Replace, actions);
        Assert.Contains(nameof(BaseLocalizer.Language), changedProperties);
        Assert.Contains(nameof(BaseLocalizer.LanguageIndex), changedProperties);
        Assert.Contains(nameof(BaseLocalizer.CurrentCulture), changedProperties);
    }

    [Fact]
    public void JsonLocalizer_CultureHierarchyAndPerKeyFallback()
    {
        var localizer = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["en"] = Utf8Stream("""{"OnlyEn":"EN","Shared":"EN_S","Tw":"EN_TW"}"""),
                ["zh"] = Utf8Stream("""{"Shared":"ZH_S","Tw":"ZH_TW"}"""),
                ["zh-TW"] = Utf8Stream("""{"Tw":"TW"}"""),
            }
        )
        {
            FallbackLanguage = "en",
        };

        localizer.Language = "zh-TW";
        Assert.Equal("zh-TW", localizer.Language);
        Assert.Equal("TW", localizer.Get("Tw"));
        Assert.Equal("ZH_S", localizer.Get("Shared"));
        Assert.Equal("EN", localizer.Get("OnlyEn"));

        // Unlisted region zh-CN falls back to zh, then en.
        localizer.Language = "zh-CN";
        Assert.Equal("zh", localizer.Language);
        Assert.Equal("ZH_S", localizer.Get("Shared"));
        Assert.Equal("EN", localizer.Get("OnlyEn"));
    }

    [Fact]
    public void JsonLocalizer_DirectoryErrorsAndNewLineUnescaping()
    {
        var missingDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var missingLocalizer = new JsonLocalizer(missingDir);
        Assert.Throws<DirectoryNotFoundException>(() => missingLocalizer.Reload());

        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllText(Path.Combine(tempDir, "en.json"), """{"Line":"A\\nB"}""");

            var unescaped = new JsonLocalizer(tempDir) { Language = "en", FallbackLanguage = "en" };
            Assert.Equal("A\nB", unescaped.Get("Line"));

            var literal = new JsonLocalizer(tempDir)
            {
                Language = "en",
                FallbackLanguage = "en",
                UnescapeNewLines = false,
            };
            Assert.Equal(@"A\nB", literal.Get("Line"));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void TabLocalizer_HandlesBlankLinesMissingColumnsAndEmptyFile()
    {
        var tsv = "\ten\tzh\nWelcome\tHello\t你好\nOnlyEn\tEnglishOnly\nEmptyZh\tFallback\t\n\n   \n";
        var localizer = new TabLocalizer(Utf8Stream(tsv))
        {
            FallbackLanguage = "en",
            Language = "zh",
        };

        Assert.Equal("你好", localizer.Get("Welcome"));
        Assert.Equal("EnglishOnly", localizer.Get("OnlyEn"));
        Assert.Equal("Fallback", localizer.Get("EmptyZh"));
        Assert.False(localizer.TryGet("DoesNotExist", out _));

        var empty = new TabLocalizer(Utf8Stream(""));
        Assert.Throws<InvalidDataException>(() => empty.Reload());
    }

    [Fact]
    public void ResXLocalizer_LoadsSwitchesAndFallsBack()
    {
        var rm = new InMemoryResourceManager(
            new Dictionary<string, Dictionary<string, string>>
            {
                ["en"] = new() { ["Welcome"] = "Hello", ["OnlyEn"] = "EN" },
                ["zh"] = new() { ["Welcome"] = "你好" },
            }
        );

        CultureInfo? notifiedCulture = null;
        var localizer = new ResXLocalizer(rm, ["en", "zh"], c => notifiedCulture = c)
        {
            FallbackLanguage = "en",
            Language = "zh",
        };

        Assert.Equal("你好", localizer.Get("Welcome"));
        Assert.Equal("EN", localizer.Get("OnlyEn"));
        Assert.Equal("zh", notifiedCulture?.Name);
        Assert.False(localizer.TryGet("Missing", out _));
    }

    [Fact]
    public void MissingKeyAndFormattingBehavior()
    {
        var localizer = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["en"] = Utf8Stream("""{"Greet":"Hello, {0}!","Broken":"Hello, {0"}"""),
            }
        )
        {
            FallbackLanguage = "en",
            Language = "en",
            MissingKeyBehavior = MissingKeyBehavior.ThrowException,
        };

        // Reload must not throw even when "en" has no display name key.
        localizer.Reload();
        Assert.Equal(["en"], localizer.DisplayLanguages);

        Assert.Equal("Hello, Alice!", localizer.Get("Greet", "Alice"));
        Assert.Equal("Hello, {0", localizer.Get("Broken", "Alice"));
        Assert.Throws<KeyNotFoundException>(() => localizer.Get("Unknown"));

        localizer.MissingKeyBehavior = MissingKeyBehavior.ReturnKey;
        Assert.Equal("Unknown", localizer.Get("Unknown"));

        localizer.MissingKey += (_, e) => e.FallbackValue = $"[{e.Key}]";
        Assert.Equal("[Unknown]", localizer.Get("Unknown"));
    }

    [Fact]
    public void StaticLocalizer_PreservesSubscriptionsAcrossSetLocalizer()
    {
        var notifications = 0;
        void Handler(object? sender, EventArgs e) => notifications++;

        Localizer.LanguageChanged += Handler;
        try
        {
            var first = new JsonLocalizer(
                new Dictionary<string, Func<Stream>> { ["en"] = Utf8Stream("""{"K":"1"}""") }
            )
            {
                Language = "en",
            };
            Localizer.SetLocalizer(first);
            Assert.Equal(1, notifications);
            Assert.Same(first, Localizer.Current);
            Assert.True(Localizer.TryGet("K", out var v1));
            Assert.Equal("1", v1);

            var second = new JsonLocalizer(
                new Dictionary<string, Func<Stream>>
                {
                    ["en"] = Utf8Stream("""{"K":"2 {0}"}"""),
                    ["zh"] = Utf8Stream("""{"K":"二 {0}"}"""),
                }
            )
            {
                FallbackLanguage = "en",
                Language = "en",
            };
            Localizer.SetLocalizer(second);
            Assert.Equal(2, notifications);
            Assert.Equal("2 ok", Localizer.Get("K", "ok"));

            // Old localizer must no longer notify subscribers.
            first.FireLanguageChanged();
            Assert.Equal(2, notifications);

            // New localizer notifies preserved subscriber.
            Localizer.Language = "zh";
            Assert.Equal(3, notifications);
            Assert.Equal("二 ok", Localizer.Get("K", "ok"));
        }
        finally
        {
            Localizer.LanguageChanged -= Handler;
            Localizer.SetLocalizer(new TestLocalizer());
        }
    }

    [Fact]
    public void Format_InterpolatedString_TranslatesFallsBackAndRecovers()
    {
        var tsv = "\ten\tzh\n"
            + "Hello, {0}!\tHello, {0}!\t你好，{0}！\n"
            + "{0:N0} items\t{0:N0} items\t共 {0:N0} 项\n"
            + "Broken {0}\tBroken {0}\t损坏 {0} {1}\n"
            + "Plain\tPlain\t纯文本\n";

        var localizer = new TabLocalizer(Utf8Stream(tsv))
        {
            FallbackLanguage = "en",
            Language = "zh",
        };

        var user = "Alice";
        var count = 1234;
        Assert.Equal("你好，Alice！", localizer.Format($"Hello, {user}!"));
        Assert.Equal("共 1,234 项", localizer.Format($"{count:N0} items"));
        Assert.Equal("纯文本", localizer.Format($"Plain"));

        // Broken translated template falls back to formatting the original template.
        Assert.Equal("Broken 42", localizer.Format($"Broken {42}"));

        // Missing template falls back to formatting the original interpolated string and raises MissingKey.
        string? missedKey = null;
        localizer.MissingKey += (_, e) => missedKey = e.Key;
        Assert.Equal("Missing 99", localizer.Format($"Missing {99}"));
        Assert.Equal("Missing {0}", missedKey);

        // MissingKey handler can supply a custom fallback template.
        localizer.MissingKey += (_, e) => e.FallbackValue = "Custom: {0}";
        Assert.Equal("Custom: 99", localizer.Format($"Missing {99}"));

        // Static Localizer.Format delegates to active localizer.
        try
        {
            Localizer.SetLocalizer(localizer);
            Assert.Equal("你好，Alice！", Localizer.Format($"Hello, {user}!"));
            Localizer.Language = "en";
            Assert.Equal("Hello, Alice!", Localizer.Format($"Hello, {user}!"));
            Assert.Throws<ArgumentNullException>(() => Localizer.Format(null!));
        }
        finally
        {
            Localizer.SetLocalizer(new TestLocalizer());
        }
    }

    [Fact]
    public void LocalizeExtension_FormatsStaticDynamicAndElementArguments()
    {
        var tsv = "\ten\tzh\n"
            + "Greeting\tHello, {0}!\t你好，{0}！\n"
            + "Progress\t{0} of {1} ({2})\t进度 {0}/{1}（{2}）\n"
            + "AltGreeting\tHi, {0}!\t嗨，{0}！\n";

        var localizer = new TabLocalizer(Utf8Stream(tsv))
        {
            FallbackLanguage = "en",
            Language = "en",
        };

        try
        {
            Localizer.SetLocalizer(localizer);

            // 1. Static key + static arguments (returns single BindingBase, updates on language switch)
            var staticExt = new LocalizeExtension("Greeting", "Alice");
            var staticBinding = Assert.IsAssignableFrom<BindingBase>(staticExt.ProvideValue(null!));
            Assert.IsNotType<MultiBinding>(staticBinding);

            // 2. Static key + bound & static mixed arguments via MultiBinding
            var mixedExt = new LocalizeExtension("Progress", new Binding("Done"), 10, new Binding("Tag"));
            var mixedMulti = Assert.IsType<MultiBinding>(mixedExt.ProvideValue(null!));
            Assert.Equal(3, mixedMulti.Bindings.Count); // LanguageChanged + Done + Tag
            var converter = Assert.IsAssignableFrom<IMultiValueConverter>(mixedMulti.Converter);

            // UnsetValue waits gracefully instead of rendering "(unset)"
            var pending = converter.Convert([1, AvaloniaProperty.UnsetValue, "ok"], typeof(string), null, CultureInfo.InvariantCulture);
            Assert.Same(BindingOperations.DoNothing, pending);

            // Resolved values format in active language
            var enResult = converter.Convert([1, 3, "ok"], typeof(string), null, CultureInfo.InvariantCulture);
            Assert.Equal("3 of 10 (ok)", enResult);

            // Language switch updates output on next notification
            Localizer.Language = "zh";
            var zhResult = converter.Convert([2, 3, "ok"], typeof(string), null, CultureInfo.InvariantCulture);
            Assert.Equal("进度 3/10（ok）", zhResult);

            // BindingNotification with value unwraps cleanly
            var wrapped = new BindingNotification(7);
            var unwrappedResult = converter.Convert([2, wrapped, "done"], typeof(string), null, CultureInfo.InvariantCulture);
            Assert.Equal("进度 7/10（done）", unwrappedResult);

            // 3. Dynamic key + bound argument
            var dynExt = new LocalizeExtension(new Binding("Key"), new Binding("Name"));
            var dynMulti = Assert.IsType<MultiBinding>(dynExt.ProvideValue(null!));
            Assert.Equal(3, dynMulti.Bindings.Count); // LanguageChanged + Key + Name
            var dynConverter = Assert.IsAssignableFrom<IMultiValueConverter>(dynMulti.Converter);
            Assert.Equal("嗨，Bob！", dynConverter.Convert([1, "AltGreeting", "Bob"], typeof(string), null, CultureInfo.InvariantCulture));
            Localizer.Language = "en";
            Assert.Equal("Hi, Bob!", dynConverter.Convert([2, "AltGreeting", "Bob"], typeof(string), null, CultureInfo.InvariantCulture));

            // 4. Property-element Args collection syntax
            var elemExt = new LocalizeExtension { Key = "Progress" };
            elemExt.Args.Add(new Binding("A"));
            elemExt.Args.Add(new Binding("B"));
            elemExt.Args.Add("static");
            var elemMulti = Assert.IsType<MultiBinding>(elemExt.ProvideValue(null!));
            Assert.Equal(3, elemMulti.Bindings.Count); // LanguageChanged + A + B
            var elemConverter = Assert.IsAssignableFrom<IMultiValueConverter>(elemMulti.Converter);
            Assert.Equal("2 of 5 (static)", elemConverter.Convert([1, 2, 5], typeof(string), null, CultureInfo.InvariantCulture));
        }
        finally
        {
            Localizer.SetLocalizer(new TestLocalizer());
        }
    }

    [Fact]
    public void CsvLocalizer_SupportsRfc4180QuotedMultilineDelimiterAndFallback()
    {
        var csv = "\uFEFF,en,zh,zh-TW\r\n"
            + "Greeting,\"Hello, {0}!\",\"你好，{0}！\",\r\n"
            + "Quote,\"Say \"\"Hi\"\"\",\"说 \"\"嗨\"\"\",\r\n"
            + "MultiLine,\"Line 1\r\nLine 2\",\"第一行\n第二行\",\r\n"
            + "EscapedNl,A\\nB,甲\\n乙,\r\n"
            + "OnlyEn,Fallback Only,,\r\n"
            + "en,English,英文,英文\r\n"
            + "zh,Chinese,中文,簡體中文\r\n"
            + "zh-TW,Traditional Chinese,繁体中文,繁體中文\r\n";

        var localizer = new CsvLocalizer(Utf8Stream(csv))
        {
            FallbackLanguage = "en",
            Language = "zh-TW",
        };

        Assert.Equal("zh-TW", localizer.Language);
        Assert.Equal("你好，Alice！", localizer.Get("Greeting", "Alice")); // zh-TW -> zh fallback
        Assert.Equal("Say \"Hi\"", new CsvLocalizer(Utf8Stream(csv)) { Language = "en" }.Get("Quote"));
        Assert.Equal("说 \"嗨\"", localizer.Get("Quote"));
        Assert.Equal("第一行\n第二行", localizer.Get("MultiLine"));
        Assert.Equal("甲\n乙", localizer.Get("EscapedNl"));
        Assert.Equal("Fallback Only", localizer.Get("OnlyEn")); // zh-TW -> zh -> en fallback

        localizer.Language = "en";
        Assert.Equal("Line 1\r\nLine 2", localizer.Get("MultiLine"));

        // Custom semicolon delimiter
        var semiCsv = ";en;zh\nKey;\"Hello; world\";\"你好；世界\"\n";
        var semiLocalizer = new CsvLocalizer(Utf8Stream(semiCsv), delimiter: ';') { Language = "zh" };
        Assert.Equal("你好；世界", semiLocalizer.Get("Key"));

        // Invalid / empty CSV throws InvalidDataException
        Assert.Throws<InvalidDataException>(() => new CsvLocalizer(Utf8Stream("")).Reload());
        Assert.Throws<InvalidDataException>(() => new CsvLocalizer(Utf8Stream(",en\nK,\"unterminated")).Reload());
    }

    [Fact]
    public void GetPlural_SelectsZeroOneOtherAndBaseFallback()
    {
        var tsv = "\ten\tzh\n"
            + "Item.Zero\tNo items\t没有项目\n"
            + "Item.One\t{0} item\t{0} 个项目\n"
            + "Item.Other\t{0:N0} items\t{0:N0} 个项目\n"
            + "FolderFile.One\t{0} file in {1}\t{1} 中有 {0} 个文件\n"
            + "FolderFile.Other\t{0} files in {1}\t{1} 中有 {0} 个文件\n"
            + "Plain\tTotal: {0}\t总计：{0}\n";

        var localizer = new TabLocalizer(Utf8Stream(tsv))
        {
            FallbackLanguage = "en",
            Language = "en",
        };

        Assert.Equal("No items", localizer.GetPlural("Item", 0));
        Assert.Equal("1 item", localizer.GetPlural("Item", 1));
        Assert.Equal("-1 item", localizer.GetPlural("Item", -1));
        Assert.Equal("1,234 items", localizer.GetPlural("Item", 1234));

        // Additional arguments start at {1} with count at {0}; Zero falls back to Other when .Zero is absent.
        Assert.Equal("0 files in Docs", localizer.GetPlural("FolderFile", 0, "Docs"));
        Assert.Equal("1 file in Docs", localizer.GetPlural("FolderFile", 1, "Docs"));
        Assert.Equal("5 files in Docs", localizer.GetPlural("FolderFile", 5, "Docs"));

        // Falls back to base key when no plural suffixes exist.
        Assert.Equal("Total: 7", localizer.GetPlural("Plain", 7));

        // Missing key uses configured MissingKeyBehavior.
        Assert.Equal("en:MissingPlural", localizer.GetPlural("MissingPlural", 3));

        // Switch language & test static Localizer.GetPlural.
        try
        {
            Localizer.SetLocalizer(localizer);
            Localizer.Language = "zh";
            Assert.Equal("没有项目", Localizer.GetPlural("Item", 0));
            Assert.Equal("1,234 个项目", Localizer.GetPlural("Item", 1234));
            Assert.Equal("Docs 中有 5 个文件", Localizer.GetPlural("FolderFile", 5, "Docs"));
        }
        finally
        {
            Localizer.SetLocalizer(new TestLocalizer());
        }
    }

    [Fact]
    public void JsonLocalizer_SupportsNestedObjectsCommentsAndPerKeyFallback()
    {
        var enJson = """
            {
              // App-level strings
              "Title": "My App",
              "Menu": {
                "File": {
                  "Open": "Open",
                  "Save": "Save",
                },
                "Help": "Help"
              }
            }
            """;
        var zhJson = """
            {
              /* Partial nested override */
              "Title": "我的应用",
              "Menu": {
                "File": {
                  "Open": "打开",
                  "Save": null
                }
              }
            }
            """;

        var localizer = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["en"] = Utf8Stream(enJson),
                ["zh"] = Utf8Stream(zhJson),
            }
        )
        {
            FallbackLanguage = "en",
            Language = "zh",
        };

        Assert.Equal("我的应用", localizer.Get("Title"));
        Assert.Equal("打开", localizer.Get("Menu.File.Open"));
        // Null and missing keys in nested JSON fall back to fallback language.
        Assert.Equal("Save", localizer.Get("Menu.File.Save"));
        Assert.Equal("Help", localizer.Get("Menu.Help"));

        // Unsupported JSON value types throw InvalidDataException.
        var invalidLocalizer = new JsonLocalizer(
            new Dictionary<string, Func<Stream>>
            {
                ["en"] = Utf8Stream("""{"Count": 123}"""),
            }
        )
        {
            Language = "en",
        };
        Assert.Throws<InvalidDataException>(() => invalidLocalizer.Reload());
    }

    [Fact]
    public void FlowDirection_And_CurrentCulture_ReflectActiveLanguageAndNotify()
    {
        var tsv = "\ten\tar\tzh\n"
            + "Hello\tHello\tمرحبا\t你好\n"
            + "en\tEnglish\tالإنجليزية\t英语\n"
            + "ar\tArabic\tالعربية\t阿拉伯语\n"
            + "zh\tChinese\tالصينية\t中文\n";

        var localizer = new TabLocalizer(Utf8Stream(tsv))
        {
            FallbackLanguage = "en",
            Language = "en",
        };

        var changedProperties = new List<string>();
        localizer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null)
                changedProperties.Add(e.PropertyName);
        };

        var observedDirections = new List<FlowDirection>();

        try
        {
            Localizer.SetLocalizer(localizer);
            Assert.Equal("en", Localizer.CurrentCulture.TwoLetterISOLanguageName);
            Assert.Equal(FlowDirection.LeftToRight, Localizer.FlowDirection);

            var binding = new FlowDirectionExtension().ProvideValue(null!);
            var target = new FlowDirectionTarget();
            using var sub = target.Bind(FlowDirectionTarget.DirectionProperty, (BindingBase)binding);
            observedDirections.Add(target.Direction);

            Localizer.Language = "ar";
            Assert.Equal("ar", Localizer.CurrentCulture.TwoLetterISOLanguageName);
            Assert.Equal(FlowDirection.RightToLeft, Localizer.FlowDirection);
            Assert.Equal(FlowDirection.RightToLeft, localizer.FlowDirection);
            Assert.Equal(FlowDirection.RightToLeft, target.Direction);
            Assert.Contains(nameof(BaseLocalizer.FlowDirection), changedProperties);
            observedDirections.Add(target.Direction);

            Localizer.Language = "zh";
            Assert.Equal(FlowDirection.LeftToRight, Localizer.FlowDirection);
            Assert.Equal(FlowDirection.LeftToRight, target.Direction);
            observedDirections.Add(target.Direction);

            Assert.Equal(
                [FlowDirection.LeftToRight, FlowDirection.RightToLeft, FlowDirection.LeftToRight],
                observedDirections
            );
        }
        finally
        {
            Localizer.SetLocalizer(new TestLocalizer());
        }
    }

    [Fact]
    public void CompositeLocalizer_ResolvesInPriorityOrderAndMergesLanguages()
    {
        var appTsv = "\ten\tzh\n"
            + "Title\tApp Title\t应用标题\n"
            + "Shared\tApp Override\t应用覆盖\n"
            + "en\tEnglish\t英语\n"
            + "zh\tChinese\t中文\n";

        var libTsv = "\ten\tzh\tja\n"
            + "Shared\tLib Default\t库默认\tライブラリ\n"
            + "LibOnly\tFrom Library\t来自控件库\tライブラリ専用\n"
            + "ja\tJapanese\t日语\t日本語\n";

        var composite = new CompositeLocalizer(
            new TabLocalizer(Utf8Stream(appTsv)),
            new TabLocalizer(Utf8Stream(libTsv))
        )
        {
            FallbackLanguage = "en",
            Language = "zh",
        };

        Assert.Equal(["en", "zh", "ja"], composite.Languages);
        Assert.Equal("应用标题", composite.Get("Title"));
        Assert.Equal("应用覆盖", composite.Get("Shared"));
        Assert.Equal("来自控件库", composite.Get("LibOnly"));
        Assert.Equal(["英语", "中文", "日语"], composite.DisplayLanguages);

        composite.Language = "ja";
        Assert.Equal("ライブラリ専用", composite.Get("LibOnly"));
        // App override falls back to "en" when "ja" is absent in app source; still takes priority for overridden key.
        Assert.Equal("App Title", composite.Get("Title"));

        Assert.False(composite.TryGet("NonExistent", out _));
        Assert.Equal("ja:NonExistent", composite.Get("NonExistent"));
    }

    [Fact]
    public void LocalizeExtension_StringFormat_AppliesToStaticAndDynamicBindings()
    {
        var tsv = "\ten\tzh\n"
            + "Username\tUsername\t用户名\n"
            + "Greeting\tHello {0}\t你好 {0}\n";

        var localizer = new TabLocalizer(Utf8Stream(tsv))
        {
            FallbackLanguage = "en",
            Language = "en",
        };

        try
        {
            Localizer.SetLocalizer(localizer);

            // Static key + StringFormat
            var staticExt = new LocalizeExtension("Username") { StringFormat = "{0}:" };
            var target1 = new StringTarget();
            using var sub1 = target1.Bind(StringTarget.TextProperty, (BindingBase)staticExt.ProvideValue(null!));
            Assert.Equal("Username:", target1.Text);

            Localizer.Language = "zh";
            Assert.Equal("用户名:", target1.Text);

            // Static key + arg + StringFormat
            var argExt = new LocalizeExtension("Greeting", "Alice") { StringFormat = "[{0}]" };
            var target2 = new StringTarget();
            using var sub2 = target2.Bind(StringTarget.TextProperty, (BindingBase)argExt.ProvideValue(null!));
            Assert.Equal("[你好 Alice]", target2.Text);

            // Dynamic key binding + StringFormat
            var vm = new DynamicKeyVm { Key = "Username" };
            var dynExt = new LocalizeExtension(new Binding(nameof(DynamicKeyVm.Key))) { StringFormat = "{0}:" };
            var target3 = new StringTarget { DataContext = vm };
            using var sub3 = target3.Bind(StringTarget.TextProperty, (BindingBase)dynExt.ProvideValue(null!));
            Assert.Equal("用户名:", target3.Text);

            Localizer.Language = "en";
            Assert.Equal("Username:", target3.Text);

            // Invalid StringFormat safely returns unformatted localized string
            var badFmtExt = new LocalizeExtension("Username") { StringFormat = "{invalid" };
            var target4 = new StringTarget();
            using var sub4 = target4.Bind(StringTarget.TextProperty, (BindingBase)badFmtExt.ProvideValue(null!));
            Assert.Equal("Username", target4.Text);
        }
        finally
        {
            Localizer.SetLocalizer(new TestLocalizer());
        }
    }

    [Fact]
    public void FromAsset_ValidatesNullArgumentsAndConstructsLocalizers()
    {
        Assert.Throws<ArgumentNullException>(() => TabLocalizer.FromAsset(null!));
        Assert.Throws<ArgumentNullException>(() => CsvLocalizer.FromAsset(null!));
        Assert.Throws<ArgumentNullException>(() => JsonLocalizer.FromAssets(null!));

        var tab = TabLocalizer.FromAsset(new Uri("avares://TestApp/Assets/Languages.tab"));
        var csv = CsvLocalizer.FromAsset(new Uri("avares://TestApp/Assets/Languages.csv"), delimiter: ';');
        var json = JsonLocalizer.FromAssets(new Dictionary<string, Uri>
        {
            ["en"] = new Uri("avares://TestApp/Assets/Languages/en.json"),
        });

        Assert.NotNull(tab);
        Assert.NotNull(csv);
        Assert.NotNull(json);
    }

    private sealed class FlowDirectionTarget : AvaloniaObject
    {
        public static readonly StyledProperty<FlowDirection> DirectionProperty =
            AvaloniaProperty.Register<FlowDirectionTarget, FlowDirection>(nameof(Direction));

        public FlowDirection Direction
        {
            get => GetValue(DirectionProperty);
            set => SetValue(DirectionProperty, value);
        }
    }

    private sealed class StringTarget : StyledElement
    {
        public static readonly StyledProperty<string?> TextProperty =
            AvaloniaProperty.Register<StringTarget, string?>(nameof(Text));

        public string? Text
        {
            get => GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }
    }

    private sealed class DynamicKeyVm
    {
        public string Key { get; set; } = "";
    }

    private sealed class InMemoryResourceManager(
        Dictionary<string, Dictionary<string, string>> resources
    ) : ResourceManager
    {
        public override string? GetString(string name, CultureInfo? culture)
        {
            var code = culture?.Name ?? "";
            if (resources.TryGetValue(code, out var table) && table.TryGetValue(name, out var value))
                return value;

            return null;
        }
    }
}
