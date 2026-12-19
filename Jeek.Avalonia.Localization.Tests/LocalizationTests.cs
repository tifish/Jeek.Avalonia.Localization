using System.Collections.Specialized;
using System.Globalization;
using System.Resources;
using System.Text;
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
