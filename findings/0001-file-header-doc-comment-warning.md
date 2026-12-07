# 0001: `/** */` file headers fail the build with CS1587

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `project-scaffolding`

## Context
The Rules require every file to start with a `/** ... */` header block, and multi-line comments to use the same style. The build also generates XML documentation (`GenerateDocumentationFile`) so that a missing comment on a public member fails the build (CS1591), and treats all warnings as errors.

## Symptoms
The first build failed on the header of every C# file:

```
src/Termde.Core/ProductInfo.cs(1,1): error CS1587: XML comment is not placed on a valid language element
```

## Cause
C# treats any comment starting with `/**` as a documentation comment, just like `///`. A documentation comment must sit directly above a type or member. The file header sits above `using` directives and the namespace, so the compiler reports CS1587, and `TreatWarningsAsErrors` turns that into an error. A `/** */` block comment inside a method body triggers the same warning.

## Resolution
CS1587 is suppressed for the whole repository in `Directory.Build.props` (`<NoWarn>$(NoWarn);CS1587</NoWarn>`). This keeps the comment style from the Rules everywhere.

Documentation of types and members still works: C# reads XML tags inside `/** */` blocks, so comments like the one below satisfy CS1591, which stays enforced (verified by building an undocumented public type, which failed with CS1591):

```csharp
/**
* <summary>
* Identifies the product: its name and the version of the running build.
* </summary>
*/
public static class ProductInfo
```

Trade-off: a documentation comment placed by mistake where it does not attach to anything is no longer reported.

## References
- [CS1587](https://learn.microsoft.com/dotnet/csharp/misc/cs1587)
- [Delimited documentation comments in the C# specification](https://learn.microsoft.com/dotnet/csharp/language-reference/language-specification/documentation-comments)
