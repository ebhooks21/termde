/**
* LanguageServerConfiguration.cs
* Author: Eric Hooks, 2026
* Purpose: What a configuration file says of one language server, in [language-servers.ID]:
* each value it gives takes the place of the definition's.
*/

using System.Text.Json.Nodes;
using Termde.Sdk.LanguageServers;

namespace Termde.Core.LanguageServers;

/**
* <summary>
* A configuration file's table for a language server. What it does not give is null, and stays
* as the layers below have it.
* </summary>
* <param name="Id">The server's id.</param>
* <param name="Origin">Where the table is, for messages, such as "~/.config/termde/config.toml line 12".</param>
*/
public sealed record LanguageServerConfiguration(string Id, string Origin)
{
    /** <summary>Whether the server may run.</summary> */
    public bool? IsEnabled { get; init; }

    /** <summary>The name shown.</summary> */
    public string? Name { get; init; }

    /** <summary>The languages served.</summary> */
    public IReadOnlyList<string>? Languages { get; init; }

    /** <summary>The program.</summary> */
    public string? Command { get; init; }

    /** <summary>Its arguments.</summary> */
    public IReadOnlyList<string>? Arguments { get; init; }

    /** <summary>Environment variables, added to those below.</summary> */
    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /** <summary>The root markers.</summary> */
    public IReadOnlyList<string>? RootMarkers { get; init; }

    /** <summary>The initialization options, put into those below, table by table.</summary> */
    public JsonObject? InitializationOptions { get; init; }

    /** <summary>The settings, put into those below, table by table.</summary> */
    public JsonObject? Settings { get; init; }

    /** <summary>How to install it.</summary> */
    public string? InstallHint { get; init; }

    /**
    * <summary>
    * Puts what the table gives in place of a definition's values.
    * </summary>
    * <param name="definition">The definition from the layers below; null when there is none.</param>
    * <returns>The definition; null when there is none below and the table does not give a command and languages.</returns>
    */
    internal LanguageServerDefinition? ApplyTo(LanguageServerDefinition? definition)
    {
        if (definition is null)
        {
            if (Command is null || Languages is null)
            {
                return null;
            }

            definition = new LanguageServerDefinition { Id = Id, Name = Id, Command = Command, Languages = Languages };
        }

        return definition with
        {
            Name = Name ?? definition.Name,
            Languages = Languages ?? definition.Languages,
            Command = Command ?? definition.Command,
            Arguments = Arguments ?? definition.Arguments,
            Environment = Environment is null ? definition.Environment : new Dictionary<string, string>([.. definition.Environment.Where(variable => !Environment.ContainsKey(variable.Key)), .. Environment]),
            RootMarkers = RootMarkers ?? definition.RootMarkers,
            InitializationOptions = Merge(definition.InitializationOptions, InitializationOptions),
            Settings = Merge(definition.Settings, Settings),
            InstallHint = InstallHint ?? definition.InstallHint,
        };
    }

    /**
    * <summary>
    * Whether another table gives the same values, wherever it is.
    * </summary>
    * <param name="other">The other table.</param>
    * <returns>True when it does.</returns>
    */
    internal bool Matches(LanguageServerConfiguration other)
    {
        return Id == other.Id
            && IsEnabled == other.IsEnabled
            && Name == other.Name
            && Command == other.Command
            && InstallHint == other.InstallHint
            && SameList(Languages, other.Languages)
            && SameList(Arguments, other.Arguments)
            && SameList(RootMarkers, other.RootMarkers)
            && (Environment is null ? other.Environment is null : other.Environment is not null && SameVariables(Environment, other.Environment))
            && JsonNode.DeepEquals(InitializationOptions, other.InitializationOptions)
            && JsonNode.DeepEquals(Settings, other.Settings);
    }

    /**
    * <summary>
    * Whether two sets of environment variables are the same.
    * </summary>
    * <param name="first">One set.</param>
    * <param name="second">The other.</param>
    * <returns>True when they are.</returns>
    */
    internal static bool SameVariables(IReadOnlyDictionary<string, string> first, IReadOnlyDictionary<string, string> second)
    {
        return first.Count == second.Count && first.All(variable => second.TryGetValue(variable.Key, out string? value) && value == variable.Value);
    }

    /**
    * <summary>
    * Whether two lists are the same, or both missing.
    * </summary>
    * <param name="first">One list.</param>
    * <param name="second">The other.</param>
    * <returns>True when they are.</returns>
    */
    private static bool SameList(IReadOnlyList<string>? first, IReadOnlyList<string>? second)
    {
        return first is null ? second is null : second is not null && first.SequenceEqual(second, StringComparer.Ordinal);
    }

    /**
    * <summary>
    * Puts an object's values into another's: objects in both are merged in turn, and any other
    * value takes the place of the one below.
    * </summary>
    * <param name="below">The object below; null for none.</param>
    * <param name="above">The object whose values win; null for none.</param>
    * <returns>A new object, or <paramref name="below"/> when there is nothing to put in.</returns>
    */
    private static JsonObject? Merge(JsonObject? below, JsonObject? above)
    {
        if (above is null)
        {
            return below;
        }

        JsonObject merged = below?.DeepClone().AsObject() ?? [];
        foreach (KeyValuePair<string, JsonNode?> entry in above)
        {
            merged[entry.Key] = entry.Value is JsonObject inner && merged[entry.Key] is JsonObject existing
                ? Merge(existing, inner)!.DeepClone()
                : entry.Value?.DeepClone();
        }

        return merged;
    }
}
