/**
* TextMateGrammars.cs
* Author: Eric Hooks, 2026
* Purpose: Loads the TextMate grammars of the language packages into TextMateSharp, each when a
* file of its language is first highlighted, with the grammars it includes. Loading one and
* compiling its regular expressions takes a good part of a second, so it can be done on
* another thread. A grammar that cannot be read is logged and its files are shown without
* colors.
*/

using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;
using Termde.Core.Languages;
using Termde.Sdk.Text;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Grammars.Reader;
using TextMateSharp.Internal.Themes.Reader;
using TextMateSharp.Internal.Types;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Termde.Core.Syntax;

/**
* <summary>
* The TextMate grammars, by language. A grammar is for one thread at a time: the one that
* loads it, then the editor loop.
* </summary>
*/
public sealed partial class TextMateGrammars
{
    /** <summary>How many of a text's first lines <see cref="GetAsync"/> tokenizes: about a tall window's.</summary> */
    private const int LinesWarmed = 60;

    /** <summary>How long one of those lines may take.</summary> */
    private static readonly TimeSpan WarmingLimit = TimeSpan.FromSeconds(1);

    /** <summary>The language packages.</summary> */
    private readonly LanguageRegistry _languages;

    /** <summary>The logger.</summary> */
    private readonly ILogger<TextMateGrammars> _logger;

    /** <summary>The grammars loaded and being loaded, by language; null for one that cannot be read.</summary> */
    private readonly ConcurrentDictionary<string, Task<IGrammar?>> _loaded = new(StringComparer.Ordinal);

    /**
    * <summary>
    * Creates the grammars.
    * </summary>
    * <param name="languages">The language packages.</param>
    * <param name="logger">Gets each grammar that cannot be read.</param>
    */
    public TextMateGrammars(LanguageRegistry languages, ILogger<TextMateGrammars> logger)
    {
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(logger);
        _languages = languages;
        _logger = logger;
    }

    /**
    * <summary>
    * The grammar of a language, loaded the first time, while the caller waits.
    * </summary>
    * <param name="languageId">The language's id, a file type's id.</param>
    * <returns>The grammar; null when the language has none, or it cannot be read.</returns>
    */
    public IGrammar? Get(string languageId)
    {
        ArgumentNullException.ThrowIfNull(languageId);
        return _loaded.GetOrAdd(languageId, id => Task.FromResult(Load(id))).GetAwaiter().GetResult();
    }

    /**
    * <summary>
    * The grammar of a language, loaded the first time on another thread, which also has it
    * tokenize a text's first lines, so the regular expressions they need are compiled when
    * the text is drawn.
    * </summary>
    * <param name="languageId">The language's id, a file type's id.</param>
    * <param name="text">The text.</param>
    * <returns>The grammar, at once when it is loaded; null when the language has none, or it cannot be read.</returns>
    */
    public Task<IGrammar?> GetAsync(string languageId, ITextSnapshot text)
    {
        ArgumentNullException.ThrowIfNull(languageId);
        ArgumentNullException.ThrowIfNull(text);
        return _languages.GetGrammar(languageId) is null
            ? Task.FromResult<IGrammar?>(null)
            : _loaded.GetOrAdd(languageId, id => Task.Run(() => Load(id, text)));
    }

    /**
    * <summary>
    * Loads a language's grammar, in a registry of its own, as TextMateSharp's is not for
    * several threads.
    * </summary>
    * <param name="languageId">The language's id.</param>
    * <param name="text">A text whose first lines to tokenize with it; null for none.</param>
    * <returns>The grammar; null when the language has none, or it cannot be read.</returns>
    */
    private IGrammar? Load(string languageId, ITextSnapshot? text = null)
    {
        if (_languages.GetGrammar(languageId) is not { } contribution)
        {
            return null;
        }

        try
        {
            IGrammar? grammar = new Registry(new Locator(this)).LoadGrammar(contribution.ScopeName);
            IStateStack? state = null;
            for (int line = 0; grammar is not null && line < Math.Min(LinesWarmed, text?.LineCount ?? 0); line++)
            {
                if (text!.GetLineLength(line) <= TextMateHighlighter.MaxLineLength)
                {
                    state = grammar.TokenizeLine(new LineText(text.GetLineText(line)), state, WarmingLimit).RuleStack;
                }
            }

            return grammar;
        }
        catch (Exception exception)
        {
            // A user's grammar can be wrong in any way; it must not stop the file from opening
            LogUnreadable(contribution.ScopeName, exception);
            return null;
        }
    }

    /**
    * <summary>
    * Reads the grammar with a scope name.
    * </summary>
    * <param name="scopeName">The scope name.</param>
    * <returns>The grammar; null when there is none or it cannot be read.</returns>
    */
    private IRawGrammar? Read(string scopeName)
    {
        if (_languages.ReadGrammar(scopeName) is not { } file)
        {
            return null;
        }

        try
        {
            using StreamReader reader = ReaderOf(file.Text);
            return GrammarReader.ReadGrammarSync(reader);
        }
        catch (Exception exception)
        {
            LogUnreadable(file.Location, exception);
            return null;
        }
    }

    /**
    * <summary>
    * A reader of text, as TextMateSharp takes its files.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The reader.</returns>
    */
    private static StreamReader ReaderOf(string text)
    {
        return new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(text)));
    }

    /**
    * <summary>Logs a grammar that cannot be read.</summary>
    * <param name="grammar">The grammar.</param>
    * <param name="exception">What went wrong.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "The grammar {Grammar} cannot be read, so its files are shown without colors")]
    private partial void LogUnreadable(string grammar, Exception exception);

    /**
    * <summary>
    * Gives TextMateSharp the packages' grammars, and a theme without colors: termde maps the
    * scopes to its own theme.
    * </summary>
    * <param name="owner">The grammars.</param>
    */
    private sealed class Locator(TextMateGrammars owner) : IRegistryOptions
    {
        /** <inheritdoc/> */
        public IRawTheme GetTheme(string scopeName)
        {
            return GetDefaultTheme();
        }

        /** <inheritdoc/> */
        public IRawTheme GetDefaultTheme()
        {
            using StreamReader reader = ReaderOf("{ \"name\": \"none\", \"settings\": [] }");
            return ThemeReader.ReadThemeSync(reader);
        }

        /** <inheritdoc/> */
        public IRawGrammar GetGrammar(string scopeName)
        {
            return owner.Read(scopeName)!;
        }

        /** <inheritdoc/> */
        public ICollection<string> GetInjections(string scopeName)
        {
            return [.. owner._languages.GetInjections(scopeName)];
        }
    }
}
