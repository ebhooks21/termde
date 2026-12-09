/**
* ConditionParser.cs
* Author: Eric Hooks, 2026
* Purpose: Parses the condition language (keys, comparisons, negation, and, or, parentheses)
* into a delegate that evaluates it, with precise error messages for mistakes in configuration.
*/

using System.Text;
using System.Text.RegularExpressions;
using Termde.Sdk.Context;

namespace Termde.Core.Conditions;

/**
* <summary>
* A recursive descent parser for <see cref="Condition"/>. Grammar, from loosest to
* tightest binding:
* <code>
* or      := and ("||" and)*
* and     := unary ("&amp;&amp;" unary)*
* unary   := "!" unary | primary
* primary := "(" or ")" | "true" | "false" | key [("==" | "!=") value]
* value   := word | 'quoted' | "quoted"
* </code>
* </summary>
*/
internal sealed partial class ConditionParser
{
    /** <summary>Characters that end a bare word.</summary> */
    private const string Delimiters = "()!&|='\"";

    /** <summary>The condition being parsed.</summary> */
    private readonly string _text;

    /** <summary>Its tokens, ending with an end token.</summary> */
    private readonly List<Token> _tokens;

    /** <summary>The next token to read.</summary> */
    private int _next;

    /**
    * <summary>
    * Splits a condition into tokens.
    * </summary>
    * <param name="text">The condition.</param>
    * <exception cref="ConditionSyntaxException">An operator or a quoted value is malformed.</exception>
    */
    public ConditionParser(string text)
    {
        _text = text;
        _tokens = Tokenize(text);
    }

    /** <summary>The kinds of token.</summary> */
    private enum TokenKind
    {
        /** <summary>"(".</summary> */
        OpenParenthesis,

        /** <summary>")".</summary> */
        CloseParenthesis,

        /** <summary>"!".</summary> */
        Not,

        /** <summary>"&amp;&amp;".</summary> */
        And,

        /** <summary>"||".</summary> */
        Or,

        /** <summary>"==".</summary> */
        EqualTo,

        /** <summary>"!=".</summary> */
        NotEqualTo,

        /** <summary>A bare word: a key, a value, true, or false.</summary> */
        Word,

        /** <summary>A quoted value, without its quotes.</summary> */
        Quoted,

        /** <summary>The end of the condition.</summary> */
        End,
    }

    /**
    * <summary>
    * Parses the whole condition.
    * </summary>
    * <returns>A delegate that evaluates it.</returns>
    * <exception cref="ConditionSyntaxException">The condition is not valid.</exception>
    */
    public Func<IContextKeys, bool> Parse()
    {
        Func<IContextKeys, bool> condition = ParseOr();
        Token next = Peek();
        if (next.Kind != TokenKind.End)
        {
            throw Error($"Unexpected '{next.Text}': expected '&&', '||', or the end", next);
        }

        return condition;
    }

    /**
    * <summary>
    * Checks that a name can be a context key.
    * </summary>
    * <param name="key">The name.</param>
    * <returns>True when it is a letter or underscore followed by letters, digits, underscores, and dots.</returns>
    */
    internal static bool IsValidKey(string key)
    {
        return KeyPattern().IsMatch(key);
    }

    /**
    * <summary>
    * The form of a context key.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_.]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    /**
    * <summary>
    * Splits a condition into tokens.
    * </summary>
    * <param name="text">The condition.</param>
    * <returns>The tokens, ending with an end token.</returns>
    */
    private static List<Token> Tokenize(string text)
    {
        List<Token> tokens = [];
        int position = 0;
        while (position < text.Length)
        {
            char current = text[position];
            char following = position + 1 < text.Length ? text[position + 1] : '\0';
            if (char.IsWhiteSpace(current))
            {
                position++;
                continue;
            }

            Token token = current switch
            {
                '(' => new Token(TokenKind.OpenParenthesis, "(", position),
                ')' => new Token(TokenKind.CloseParenthesis, ")", position),
                '!' when following == '=' => new Token(TokenKind.NotEqualTo, "!=", position),
                '!' => new Token(TokenKind.Not, "!", position),
                '&' when following == '&' => new Token(TokenKind.And, "&&", position),
                '|' when following == '|' => new Token(TokenKind.Or, "||", position),
                '=' when following == '=' => new Token(TokenKind.EqualTo, "==", position),
                '&' => throw new ConditionSyntaxException("Expected '&&' (a single '&' is not an operator)", text, position),
                '|' => throw new ConditionSyntaxException("Expected '||' (a single '|' is not an operator)", text, position),
                '=' => throw new ConditionSyntaxException("Expected '==' (a single '=' is not an operator)", text, position),
                '\'' or '"' => ReadQuoted(text, position),
                _ => ReadWord(text, position),
            };

            tokens.Add(token);
            position = token.End;
        }

        tokens.Add(new Token(TokenKind.End, "end of condition", text.Length));
        return tokens;
    }

    /**
    * <summary>
    * Reads a quoted value. A backslash includes the next character as it is, so a quote
    * can appear inside.
    * </summary>
    * <param name="text">The condition.</param>
    * <param name="start">The position of the opening quote.</param>
    * <returns>The token, whose text is the value without quotes.</returns>
    */
    private static Token ReadQuoted(string text, int start)
    {
        char quote = text[start];
        StringBuilder value = new();
        for (int position = start + 1; position < text.Length; position++)
        {
            char current = text[position];
            if (current == quote)
            {
                return new Token(TokenKind.Quoted, value.ToString(), start, position + 1);
            }

            if (current == '\\' && position + 1 < text.Length)
            {
                position++;
                current = text[position];
            }

            value.Append(current);
        }

        throw new ConditionSyntaxException($"The value starting with {quote} has no closing {quote}", text, start);
    }

    /**
    * <summary>
    * Reads a bare word: everything up to white space or an operator character.
    * </summary>
    * <param name="text">The condition.</param>
    * <param name="start">The position of its first character.</param>
    * <returns>The token.</returns>
    */
    private static Token ReadWord(string text, int start)
    {
        int end = start;
        while (end < text.Length && !char.IsWhiteSpace(text[end]) && !Delimiters.Contains(text[end], StringComparison.Ordinal))
        {
            end++;
        }

        return new Token(TokenKind.Word, text[start..end], start);
    }

    /**
    * <summary>
    * Parses alternatives joined by "||".
    * </summary>
    * <returns>The evaluator.</returns>
    */
    private Func<IContextKeys, bool> ParseOr()
    {
        Func<IContextKeys, bool> left = ParseAnd();
        while (Accept(TokenKind.Or))
        {
            Func<IContextKeys, bool> first = left;
            Func<IContextKeys, bool> second = ParseAnd();
            left = context => first(context) || second(context);
        }

        return left;
    }

    /**
    * <summary>
    * Parses terms joined by "&amp;&amp;".
    * </summary>
    * <returns>The evaluator.</returns>
    */
    private Func<IContextKeys, bool> ParseAnd()
    {
        Func<IContextKeys, bool> left = ParseUnary();
        while (Accept(TokenKind.And))
        {
            Func<IContextKeys, bool> first = left;
            Func<IContextKeys, bool> second = ParseUnary();
            left = context => first(context) && second(context);
        }

        return left;
    }

    /**
    * <summary>
    * Parses a term with any number of "!" in front.
    * </summary>
    * <returns>The evaluator.</returns>
    */
    private Func<IContextKeys, bool> ParseUnary()
    {
        if (Accept(TokenKind.Not))
        {
            Func<IContextKeys, bool> operand = ParseUnary();
            return context => !operand(context);
        }

        return ParsePrimary();
    }

    /**
    * <summary>
    * Parses a parenthesized condition, a constant, a key, or a comparison.
    * </summary>
    * <returns>The evaluator.</returns>
    */
    private Func<IContextKeys, bool> ParsePrimary()
    {
        Token token = Read();
        switch (token.Kind)
        {
            case TokenKind.OpenParenthesis:
                Func<IContextKeys, bool> inner = ParseOr();
                Token close = Read();
                return close.Kind == TokenKind.CloseParenthesis
                    ? inner
                    : throw Error($"Expected ')' to close the '(' at column {token.Position + 1}, but found '{close.Text}'", close);

            case TokenKind.Word when Peek().Kind is TokenKind.EqualTo or TokenKind.NotEqualTo:
                return ParseComparison(token);

            case TokenKind.Word when token.Text == "true":
                return _ => true;

            case TokenKind.Word when token.Text == "false":
                return _ => false;

            case TokenKind.Word:
                string key = CheckKey(token);
                return context => Condition.IsTruthy(context.GetValue(key));

            default:
                throw Error($"Expected a context key, '!', or '(', but found '{token.Text}'", token);
        }
    }

    /**
    * <summary>
    * Parses "key == value" or "key != value", the key already read.
    * </summary>
    * <param name="keyToken">The key.</param>
    * <returns>The evaluator.</returns>
    */
    private Func<IContextKeys, bool> ParseComparison(Token keyToken)
    {
        string key = CheckKey(keyToken);
        bool equal = Read().Kind == TokenKind.EqualTo;
        Token valueToken = Read();
        if (valueToken.Kind is not (TokenKind.Word or TokenKind.Quoted))
        {
            throw Error($"Expected a value to compare '{key}' with, but found '{valueToken.Text}'", valueToken);
        }

        string value = valueToken.Text;
        return context =>
        {
            object? actual = context.GetValue(key);
            bool same = actual is not null && string.Equals(Condition.AsText(actual), value, StringComparison.Ordinal);
            return same == equal;
        };
    }

    /**
    * <summary>
    * Checks that a word can be a context key.
    * </summary>
    * <param name="token">The word.</param>
    * <returns>The key.</returns>
    */
    private string CheckKey(Token token)
    {
        return IsValidKey(token.Text)
            ? token.Text
            : throw Error($"'{token.Text}' is not a valid context key (a letter or '_' followed by letters, digits, '_', and '.')", token);
    }

    /**
    * <summary>
    * Reads the next token if it is of the given kind.
    * </summary>
    * <param name="kind">The kind.</param>
    * <returns>True when it was read.</returns>
    */
    private bool Accept(TokenKind kind)
    {
        if (Peek().Kind != kind)
        {
            return false;
        }

        _next++;
        return true;
    }

    /**
    * <summary>
    * Returns the next token without reading it.
    * </summary>
    * <returns>The token.</returns>
    */
    private Token Peek()
    {
        return _tokens[_next];
    }

    /**
    * <summary>
    * Reads the next token; at the end, keeps returning the end token.
    * </summary>
    * <returns>The token.</returns>
    */
    private Token Read()
    {
        Token token = _tokens[_next];
        if (token.Kind != TokenKind.End)
        {
            _next++;
        }

        return token;
    }

    /**
    * <summary>
    * Creates the error for a problem at a token.
    * </summary>
    * <param name="problem">What is wrong.</param>
    * <param name="token">Where.</param>
    * <returns>The exception to throw.</returns>
    */
    private ConditionSyntaxException Error(string problem, Token token)
    {
        return new ConditionSyntaxException(problem, _text, token.Position);
    }

    /**
    * <summary>
    * A token.
    * </summary>
    * <param name="Kind">Its kind.</param>
    * <param name="Text">Its text (a quoted value without quotes).</param>
    * <param name="Position">Where it starts.</param>
    * <param name="EndPosition">Where it ends, when it differs from <paramref name="Position"/> plus the length of <paramref name="Text"/>.</param>
    */
    private readonly record struct Token(TokenKind Kind, string Text, int Position, int EndPosition = -1)
    {
        /** <summary>The position just after the token.</summary> */
        public int End => EndPosition >= 0 ? EndPosition : Position + Text.Length;
    }
}
