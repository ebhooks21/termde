/**
* BuiltInFileTypes.cs
* Author: Eric Hooks, 2026
* Purpose: The file types termde knows without any extension: their VS Code ids and names, the
* file names, extensions, interpreters, and modeline names that recognize them, and the few
* settings some need, such as tabs in Makefiles.
*/

using Termde.Core.Editors;
using Termde.Sdk.FileTypes;

namespace Termde.Core.FileTypes;

/**
* <summary>
* termde's built-in file types. The ids and most extensions are those of VS Code's built-in
* languages, and the aliases add the names Vim's and Emacs's modelines give them. Plain text
* is the registry's own.
* </summary>
*/
public sealed class BuiltInFileTypes : IFileTypeContributor
{
    /** <inheritdoc/> */
    public IEnumerable<FileTypeDefinition> GetFileTypes()
    {
        yield return new FileTypeDefinition { Id = "bat", Name = "Batch", Extensions = [".bat", ".cmd"], Aliases = ["batch", "dosbatch"] };
        yield return new FileTypeDefinition { Id = "c", Name = "C", Extensions = [".c", ".i"] };
        yield return new FileTypeDefinition
        {
            Id = "cmake",
            Name = "CMake",
            Extensions = [".cmake"],
            FileNames = ["CMakeLists.txt"],
        };
        yield return new FileTypeDefinition
        {
            Id = "cpp",
            Name = "C++",
            Extensions = [".cpp", ".cppm", ".cc", ".ccm", ".cxx", ".cxxm", ".c++", ".c++m", ".hpp", ".hh", ".hxx", ".h++", ".h", ".ii", ".ino", ".inl", ".ipp", ".ixx", ".tpp", ".txx"],
            Aliases = ["c++"],
        };
        yield return new FileTypeDefinition { Id = "csharp", Name = "C#", Extensions = [".cs", ".csx", ".cake"], Aliases = ["cs", "c#"] };
        yield return new FileTypeDefinition { Id = "css", Name = "CSS", Extensions = [".css"] };
        yield return new FileTypeDefinition
        {
            Id = "diff",
            Name = "Diff",
            Extensions = [".diff", ".patch", ".rej"],
            Aliases = ["patch"],
            FirstLine = "^(diff --git |diff -u |Index: )",
        };
        yield return new FileTypeDefinition
        {
            Id = "dockerfile",
            Name = "Dockerfile",
            Extensions = [".dockerfile", ".containerfile"],
            FileNames = ["Dockerfile", "Containerfile"],
            FileNamePatterns = ["Dockerfile.*", "Containerfile.*"],
            Aliases = ["docker"],
        };
        yield return new FileTypeDefinition { Id = "fsharp", Name = "F#", Extensions = [".fs", ".fsi", ".fsx", ".fsscript"], Aliases = ["f#"] };
        yield return new FileTypeDefinition
        {
            Id = "git-commit",
            Name = "Git Commit Message",
            FileNames = ["COMMIT_EDITMSG", "MERGE_MSG", "TAG_EDITMSG", "SQUASH_MSG"],
            Aliases = ["gitcommit"],
        };
        yield return new FileTypeDefinition { Id = "git-rebase", Name = "Git Rebase Message", FileNames = ["git-rebase-todo"], Aliases = ["gitrebase"] };
        yield return new FileTypeDefinition
        {
            Id = "go",
            Name = "Go",
            Extensions = [".go"],
            Aliases = ["golang"],

            // gofmt indents with tabs
            Settings = new Dictionary<string, object> { [EditorSettings.InsertSpaces.Key] = false },
        };
        yield return new FileTypeDefinition
        {
            Id = "groovy",
            Name = "Groovy",
            Extensions = [".groovy", ".gvy", ".gradle", ".jenkinsfile", ".nf"],
            FileNames = ["Jenkinsfile"],
            Interpreters = ["groovy"],
        };
        yield return new FileTypeDefinition
        {
            Id = "html",
            Name = "HTML",
            Extensions = [".html", ".htm", ".shtml", ".xhtml", ".xht"],
            Aliases = ["htm", "xhtml"],
            FirstLine = "(?i)^\\s*<!DOCTYPE\\s+html",
        };
        yield return new FileTypeDefinition
        {
            Id = "ignore",
            Name = "Ignore",
            Extensions = [".gitignore_global"],
            FileNames = [".gitignore", ".dockerignore", ".npmignore", ".eslintignore", ".prettierignore", ".vscodeignore", ".hgignore"],
            Aliases = ["gitignore"],
        };
        yield return new FileTypeDefinition { Id = "ini", Name = "Ini", Extensions = [".ini"], Aliases = ["dosini"] };
        yield return new FileTypeDefinition { Id = "java", Name = "Java", Extensions = [".java", ".jav"] };
        yield return new FileTypeDefinition
        {
            Id = "javascript",
            Name = "JavaScript",
            Extensions = [".js", ".es6", ".mjs", ".cjs", ".pac"],
            FileNames = ["jakefile"],
            Interpreters = ["node", "nodejs"],
            Aliases = ["js", "js2"],
        };
        yield return new FileTypeDefinition { Id = "javascriptreact", Name = "JavaScript JSX", Extensions = [".jsx"], Aliases = ["jsx"] };
        yield return new FileTypeDefinition
        {
            Id = "json",
            Name = "JSON",
            Extensions = [".json", ".bowerrc", ".jscsrc", ".webmanifest", ".js.map", ".css.map", ".ts.map", ".har", ".jslintrc", ".jsonld", ".geojson", ".ipynb", ".vuerc"],
            FileNames = ["composer.lock", ".watchmanconfig"],
        };
        yield return new FileTypeDefinition
        {
            Id = "jsonc",
            Name = "JSON with Comments",
            Extensions = [".jsonc", ".eslintrc", ".eslintrc.json", ".jsfmtrc", ".jshintrc", ".swcrc", ".hintrc", ".babelrc"],
            FileNames = ["tsconfig.json", "jsconfig.json", "babel.config.json", ".babelrc.json", ".ember-cli", "typedoc.json", "devcontainer.json", ".devcontainer.json"],
            FileNamePatterns = ["tsconfig.*.json", "jsconfig.*.json", "tsconfig-*.json", "jsconfig-*.json"],
        };
        yield return new FileTypeDefinition { Id = "kotlin", Name = "Kotlin", Extensions = [".kt", ".kts"] };
        yield return new FileTypeDefinition { Id = "latex", Name = "LaTeX", Extensions = [".tex", ".ltx", ".ctx"], Aliases = ["tex"] };
        yield return new FileTypeDefinition { Id = "less", Name = "Less", Extensions = [".less"] };
        yield return new FileTypeDefinition { Id = "lua", Name = "Lua", Extensions = [".lua"], Interpreters = ["lua", "luajit"] };
        yield return new FileTypeDefinition
        {
            Id = "makefile",
            Name = "Makefile",
            Extensions = [".mak", ".mk"],
            FileNames = ["Makefile", "GNUmakefile", "OCamlMakefile"],
            Interpreters = ["make"],
            Aliases = ["make", "makefile-gmake", "makefile-bsdmake"],

            // A recipe's lines must start with a tab
            Settings = new Dictionary<string, object> { [EditorSettings.InsertSpaces.Key] = false },
        };
        yield return new FileTypeDefinition
        {
            Id = "markdown",
            Name = "Markdown",
            Extensions = [".md", ".mkd", ".mdwn", ".mdown", ".markdown", ".markdn", ".mdtxt", ".mdtext", ".workbook"],
            Aliases = ["md"],
        };
        yield return new FileTypeDefinition { Id = "perl", Name = "Perl", Extensions = [".pl", ".pm", ".pod", ".t", ".psgi"], Interpreters = ["perl"] };
        yield return new FileTypeDefinition
        {
            Id = "php",
            Name = "PHP",
            Extensions = [".php", ".php4", ".php5", ".phtml", ".ctp"],
            Interpreters = ["php"],
            FirstLine = "^<\\?php",
        };
        yield return new FileTypeDefinition
        {
            Id = "powershell",
            Name = "PowerShell",
            Extensions = [".ps1", ".psm1", ".psd1", ".pssc", ".psrc"],
            Interpreters = ["pwsh", "powershell"],
            Aliases = ["ps1", "pwsh", "posh"],
        };
        yield return new FileTypeDefinition
        {
            Id = "properties",
            Name = "Properties",
            Extensions = [".properties", ".cfg", ".conf", ".directory", ".editorconfig"],
            FileNames = [".gitattributes", ".gitconfig", ".gitmodules", ".editorconfig", "gitconfig"],
            Aliases = ["jproperties", "conf", "gitconfig", "editorconfig"],
        };
        yield return new FileTypeDefinition
        {
            Id = "python",
            Name = "Python",
            Extensions = [".py", ".rpy", ".pyw", ".cpy", ".gyp", ".gypi", ".pyi", ".ipy", ".pyt"],
            FileNames = ["SConstruct", "SConscript"],
            Interpreters = ["python", "python2", "python3", "pypy", "pypy3"],
            Aliases = ["py"],
        };
        yield return new FileTypeDefinition { Id = "razor", Name = "Razor", Extensions = [".cshtml", ".razor"] };
        yield return new FileTypeDefinition
        {
            Id = "ruby",
            Name = "Ruby",
            Extensions = [".rb", ".rbx", ".rjs", ".gemspec", ".rake", ".ru", ".erb", ".podspec", ".rbi"],
            FileNames = ["rakefile", "gemfile", "guardfile", "podfile", "capfile", "Vagrantfile", "Brewfile"],
            Interpreters = ["ruby", "jruby", "rake"],
            Aliases = ["rb"],
        };
        yield return new FileTypeDefinition { Id = "rust", Name = "Rust", Extensions = [".rs"], Aliases = ["rs"] };
        yield return new FileTypeDefinition { Id = "scss", Name = "SCSS", Extensions = [".scss"] };
        yield return new FileTypeDefinition
        {
            Id = "shellscript",
            Name = "Shell Script",
            Extensions = [".sh", ".bash", ".zsh", ".ksh", ".bats", ".ebuild", ".eclass", ".zsh-theme"],
            FileNames = [".bashrc", ".bash_aliases", ".bash_profile", ".bash_login", ".bash_logout", ".profile", ".zshrc", ".zprofile", ".zlogin", ".zlogout", ".zshenv", ".kshrc", ".envrc", "PKGBUILD", "APKBUILD"],
            Interpreters = ["sh", "bash", "zsh", "ksh", "dash", "ash", "mksh"],
            Aliases = ["sh", "bash", "zsh", "ksh", "shell", "shell-script"],
        };
        yield return new FileTypeDefinition { Id = "sql", Name = "SQL", Extensions = [".sql", ".dsql"] };
        yield return new FileTypeDefinition { Id = "swift", Name = "Swift", Extensions = [".swift"] };
        yield return new FileTypeDefinition
        {
            Id = "toml",
            Name = "TOML",
            Extensions = [".toml"],
            FileNames = ["Cargo.lock", "Pipfile", "uv.lock", "poetry.lock"],
        };
        yield return new FileTypeDefinition
        {
            Id = "typescript",
            Name = "TypeScript",
            Extensions = [".ts", ".cts", ".mts"],
            Interpreters = ["deno", "ts-node", "tsx"],
            Aliases = ["ts"],
        };
        yield return new FileTypeDefinition { Id = "typescriptreact", Name = "TypeScript JSX", Extensions = [".tsx"] };
        yield return new FileTypeDefinition { Id = "vb", Name = "Visual Basic", Extensions = [".vb", ".brs", ".vbs", ".bas", ".vba"], Aliases = ["vbnet"] };
        yield return new FileTypeDefinition
        {
            Id = "xml",
            Name = "XML",
            Extensions =
            [
                ".xml", ".xsd", ".xsl", ".xslt", ".dtd", ".svg", ".rss", ".atom", ".xaml", ".axaml", ".resx", ".nuspec",
                ".csproj", ".fsproj", ".vbproj", ".vcxproj", ".vcxproj.filters", ".shproj", ".sqlproj", ".proj", ".props", ".targets",
                ".slnx", ".pubxml", ".runsettings", ".ruleset", ".manifest", ".plist", ".storyboard", ".xib", ".wsdl", ".xlf", ".xliff",
            ],
            FileNames = ["packages.config", "app.config", "web.config", "nuget.config"],
            FirstLine = "^\\s*<\\?xml\\b",
        };
        yield return new FileTypeDefinition
        {
            Id = "yaml",
            Name = "YAML",
            Extensions = [".yaml", ".yml", ".eyaml", ".eyml", ".cff"],
            FileNames = [".clang-format", "_clang-format", ".clang-tidy", ".clangd"],
            Aliases = ["yml"],
            FirstLine = "^#cloud-config",

            // YAML does not allow tabs for indentation
            Settings = new Dictionary<string, object> { [EditorSettings.InsertSpaces.Key] = true, [EditorSettings.TabSize.Key] = 2L },
        };
    }
}
