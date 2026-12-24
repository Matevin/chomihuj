using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Chomik;

internal static class AssetResources
{
    private const string Prefix = "Chomik.Assets.";
    private static readonly Assembly Assembly = typeof(AssetResources).Assembly;
    private static readonly HashSet<string> Names = new(
        Assembly.GetManifestResourceNames(), StringComparer.Ordinal);

    public static bool Exists(string name) => Names.Contains(Prefix + name);

    public static Stream Open(string name) =>
        Assembly.GetManifestResourceStream(Prefix + name) ??
        throw new FileNotFoundException("Missing embedded asset", name);
}
