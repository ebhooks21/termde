# 0018: An `&` in a `/** */` file header fails the build (CS1570)

- **Date:** 2026-12-08
- **Status:** Resolved
- **Found in:** Phase 1, `command-system`

## Context
The header blocks of the condition language files described the language with examples containing `&&`, such as `"editorFocus && !vimMode"`.

## Symptoms
```
src/Termde.Core/Conditions/Condition.cs(4,61): error CS1570: XML comment has badly formed XML -- 'The character(s) '&' cannot be used at this location.'
src/Termde.Core/Conditions/ConditionParser.cs(4,65): error CS1570: XML comment has badly formed XML -- 'The character(s) '&' cannot be used at this location.'
```

## Cause
A comment starting with `/**` is a documentation comment ([findings/0001](0001-file-header-doc-comment-warning.md)). Suppressing CS1587 stops the compiler from complaining about where the header sits, but it still parses the header's text as XML, so `&` and `<` must be valid XML there, as in any documentation comment.

## Resolution
The headers describe the language in words ("negation, and, or"). In documentation comments, write `&amp;&amp;` and `&lt;`, or put code in `<c>`/`<code>` elements with the same escapes; `docs/commands.md` shows the language unescaped.

## References
- [CS1570](https://learn.microsoft.com/dotnet/csharp/language-reference/compiler-messages/xml-documentation-comments)
- [findings/0001](0001-file-header-doc-comment-warning.md)
