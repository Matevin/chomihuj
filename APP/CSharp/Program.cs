using System;
using System.Linq;
using System.Windows;

namespace Chomik;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--check-assets")
            {
                var animations = new Animations();
                var cache = new FrameCache();
                foreach (string name in animations.FrameNames)
                    _ = cache.Get(name);
                using var iconStream = AssetResources.Open("chomik.ico");
                using var icon = new System.Drawing.Icon(iconStream);
                Console.WriteLine($"Validated {animations.Names.Count()} animations, {animations.FrameNames.Count()} frames.");
                return 0;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            return app.Run(new ChomikWindow());
        }
        catch (Exception ex)
        {
            if (args.Length > 0)
                Console.Error.WriteLine(ex);
            else
                MessageBox.Show(ex.Message, "Chomik", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
