# 0030: A token drawn over another brings its parents' styles, which win over the layer

- **Date:** 2026-12-10
- **Status:** Resolved
- **Found in:** Phase 3, `buffer-tabs`

## Context
`buffer-tabs` draws a tab's marks over the tab: the modified marker (`tabs.modified`) and the disk mark (`tabs.disk-changed`) over `tabs` or `tabs.active`, all over `editor`. Choosing the default styles raised the question of what a style set on `tabs` does to the marker in the active tab.

## Symptoms
`Theme.Resolve(token, layer, area)` lays the token's resolved style over the layer's, and a token's resolved style already includes everything its parents set. So a parent's style beats the layer wherever both set the same thing:
- `tabs.modified` inherits `tabs`, so a background set on `tabs` would cover `tabs.active` under the marker: a cell of the strip's color inside the active tab.
- A temporary test with a theme setting `editor` to `color234` and `editor.gutter` to `color236` found `Resolve("editor.line-number", "editor.gutter").Background` to be `color234`: the line numbers would show the editor's background inside the gutter's.
- The same holds for `editor.selection` over `editor.current-line`.

The default theme sets no background and nothing on `tabs`, so nothing shows yet. Only themes made with `CreateTheme`, and Phase 6's colorschemes, can set these.

## Cause
Inheritance and layering answer different questions, but both go through `Resolve(token)`. Inheritance fills in what a theme leaves unset on a token. Layering lays text over what it is drawn on. Under a layer, the parents a token shares with the layer (`tabs`, or `editor` for the gutter's line numbers) should come from the layer, not from the token.

## Resolution
Settled in Phase 6 `colorscheme-system`, before schemes can set these tokens. A token drawn over a layer and an area now brings its own style and its parents' only up to the first one that it shares with what is below it. The rest comes from there (`Theme.ResolveAbove`). The same goes for the layer over the area. So `tabs.modified` over `tabs.active` has the active tab's background, whatever `tabs` sets, and over an area it shares nothing with, a token still brings all its parents set. `ThemeModelTests.SharedParentsComeFromTheLayerBelow` covers the cases above.

## References
- `Termde.Sdk/Themes/Theme.cs`: `Resolve(token)`, `Resolve(token, area)`, `Resolve(token, layer, area)`, `ResolveAbove`
- [docs/themes.md](../docs/themes.md), "Tokens"
