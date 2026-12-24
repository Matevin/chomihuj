using System;
using System.IO;

namespace Chomik;

internal static class Storage
{
    public static void MoveFile(string source, string directory)
    {
        source = Path.GetFullPath(source);
        directory = Path.GetFullPath(directory);
        if (!File.Exists(source))
            throw new FileNotFoundException("Only existing files can be moved.", source);
        if (string.Equals(Path.GetDirectoryName(source), directory, StringComparison.OrdinalIgnoreCase))
            return;

        Directory.CreateDirectory(directory);
        string name = Path.GetFileNameWithoutExtension(source);
        string extension = Path.GetExtension(source);
        for (int number = 0; ; number++)
        {
            string fileName = number == 0 ? name + extension : $"{name} ({number}){extension}";
            string destination = Path.Combine(directory, fileName);
            try
            {
                File.Move(source, destination, overwrite: false);
                return;
            }
            catch (IOException) when (File.Exists(destination) || Directory.Exists(destination))
            {
                // Preserve existing files, including when another transfer created the name.
            }
        }
    }
}
