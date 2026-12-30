/**
* FileTypeDetectorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading what a file's text says about its type: the interpreter of a #!
* line, with env and its options, versions left off, and the names Vim and Emacs modelines give.
*/

using Termde.Core.FileTypes;

namespace Termde.Core.Tests.FileTypes;

/**
* <summary>
* Tests for <see cref="FileTypeDetector"/>.
* </summary>
*/
public sealed class FileTypeDetectorTests
{
    /**
    * <summary>
    * A #! line names its program directly, or after env, past env's options and variables.
    * </summary>
    * <param name="line">The first line.</param>
    * <param name="expected">The program; null for none.</param>
    */
    [Theory]
    [InlineData("#!/bin/bash", "bash")]
    [InlineData("#!/bin/bash -e", "bash")]
    [InlineData("#! /usr/bin/python3.12", "python3.12")]
    [InlineData("#!/usr/bin/env python3", "python3")]
    [InlineData("#!/usr/bin/env -S node --no-warnings", "node")]
    [InlineData("#!/usr/bin/env -i PATH=/bin perl -w", "perl")]
    [InlineData("#!/usr/bin/env", null)]
    [InlineData("#!", null)]
    [InlineData("# not a shebang", null)]
    [InlineData(null, null)]
    public void TheInterpreterIsReadFromTheShebang(string? line, string? expected)
    {
        Assert.Equal(expected, FileTypeDetector.ReadInterpreter(line));
    }

    /**
    * <summary>
    * An interpreter's version is left off its trailing digits and dots.
    * </summary>
    * <param name="interpreter">The interpreter.</param>
    * <param name="expected">The name without its version.</param>
    */
    [Theory]
    [InlineData("python3.12", "python")]
    [InlineData("pypy3", "pypy")]
    [InlineData("bash", "bash")]
    [InlineData("3.12", "3.12")]
    public void AVersionIsLeftOff(string interpreter, string expected)
    {
        Assert.Equal(expected, FileTypeDetector.WithoutVersion(interpreter));
    }

    /**
    * <summary>
    * Vim's modelines name the file type with ft, filetype, syntax, or syn, in either form and
    * with a version; Emacs's mode lines name it alone or as the mode variable, without
    * "-mode", in the first line or the second after a #! line.
    * </summary>
    * <param name="line">A line of the file.</param>
    * <param name="expected">The name; null for none.</param>
    */
    [Theory]
    [InlineData("# vim: ft=python", "python")]
    [InlineData("# vim: set filetype=ruby :", "ruby")]
    [InlineData("/* vim600: set syntax=c : */", "c")]
    [InlineData("// vi: ts=4 syn=cpp", "cpp")]
    [InlineData("<!-- ex: set ft=html: -->", "html")]
    [InlineData("# vim: ft=javascript.jsx", "javascript")]
    [InlineData("# vim: ts=4 sw=4", null)]
    [InlineData("Navi: ft=python", null)]
    [InlineData("# -*- mode: python; coding: utf-8 -*-", "python")]
    [InlineData(";; -*- Emacs-Lisp -*-", "Emacs-Lisp")]
    [InlineData("// -*- mode: c++-mode -*-", "c++")]
    [InlineData("# -*- coding: utf-8 -*-", null)]
    [InlineData("plain text", null)]
    public void ModelinesNameTheFileType(string line, string? expected)
    {
        Assert.Equal(expected, FileTypeDetector.ReadModeline([line], [line]));
    }

    /**
    * <summary>
    * Emacs's mode line counts in the second line after a #! line, and Vim's in the first or
    * last five lines only.
    * </summary>
    */
    [Fact]
    public void ModelinesAreLookedForWhereTheEditorsLook()
    {
        Assert.Equal("python", FileTypeDetector.ReadModeline(["#!/bin/false", "# -*- python -*-"], []));
        Assert.Null(FileTypeDetector.ReadModeline(["first", "# -*- python -*-"], []));

        string[] lines = ["a", "b", "c", "d", "e", "# vim: ft=lua"];
        Assert.Null(FileTypeDetector.ReadModeline(lines, []));
        Assert.Equal("lua", FileTypeDetector.ReadModeline(lines, lines));
    }

    /**
    * <summary>
    * A file name glob matches the whole name, ignoring case.
    * </summary>
    */
    [Fact]
    public void NameGlobsMatchWholeNames()
    {
        Assert.Matches(FileTypeDetector.NameGlob("Dockerfile.*"), "dockerfile.dev");
        Assert.DoesNotMatch(FileTypeDetector.NameGlob("Dockerfile.*"), "Dockerfile");
        Assert.Matches(FileTypeDetector.NameGlob("tsconfig.?.json"), "tsconfig.a.json");
        Assert.DoesNotMatch(FileTypeDetector.NameGlob("a.json"), "xa.json");
    }
}
