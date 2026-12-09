/**
* CellWidthAgreementTests.cs
* Author: Eric Hooks, 2026
* Purpose: Checks that the core's mapping of text to terminal cells puts every grapheme
* cluster where Spectre.Tui's renderer draws it, so the cursor and the text always line up.
* It fails when an update of either changes how characters are measured.
*/

using Spectre.Tui;
using Termde.Core.Text;

namespace Termde.Tui.Tests;

/**
* <summary>
* Draws lines with Spectre.Tui and compares the cells with <see cref="TextCells"/>.
* </summary>
*/
public sealed class CellWidthAgreementTests
{
    /**
    * <summary>
    * Every text cluster is drawn at the cell the core gives it, a wide one's other cells are
    * left empty, and clusters that take no cells are not drawn.
    * </summary>
    * <param name="line">The line.</param>
    */
    [Theory]
    [InlineData("plain ASCII text")]
    [InlineData("日本語のテキスト and Latin")]
    [InlineData("combining: é ä ñ")]
    [InlineData("emoji: 👍 👨‍👩‍👧 ❤️ ☺")]
    [InlineData("flags: 🇺🇸🇫🇷 skin: 👋🏽")]
    [InlineData("zero width: a​b‍c﻿d")]
    [InlineData("fullwidth: ＡＢＣ 한국어 ｶﾀｶﾅ")]
    [InlineData("box: ┌─┐ │ └─┘ arrows: → ⇒ math: ∑ ∞")]
    public void TheRendererDrawsClustersAtTheCoresCells(string line)
    {
        CellTerminal screen = CellTerminal.Draw(80, 1, context => context.SetString(0, 0, line));

        foreach (CellCluster cluster in TextCells.Enumerate(line, 4))
        {
            if (cluster.Width == 0)
            {
                continue;
            }

            string text = line.Substring(cluster.Column, cluster.Length);
            Assert.True(text == screen.SymbolAt(cluster.Cell, 0), $"\"{text}\" (U+{char.ConvertToUtf32(text, 0):X4}) is at cell {cluster.Cell} for the core, but the renderer drew \"{screen.SymbolAt(cluster.Cell, 0)}\" there.");
            for (int cell = cluster.Cell + 1; cell < cluster.Cell + cluster.Width; cell++)
            {
                Assert.Equal(string.Empty, screen.SymbolAt(cell, 0));
            }
        }

        int width = TextCells.GetLineWidth(line, 4);
        Assert.Equal(" ", screen.SymbolAt(width, 0));
    }
}
