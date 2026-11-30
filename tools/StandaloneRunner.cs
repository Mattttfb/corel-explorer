using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;

namespace CorelExplorer.Runner
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

            if (args != null && args.Any(a => string.Equals(a, "--smoke-test", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    RunSmoke();
                    Console.WriteLine("SMOKE_TEST_OK");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("SMOKE_TEST_FAILED: " + ex);
                    return 1;
                }
            }

            return RunInteractivePreview();
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            string shortName = new AssemblyName(args.Name).Name;
            if (string.Equals(shortName, "CorelExplorer", StringComparison.OrdinalIgnoreCase))
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string candidate = Path.Combine(baseDir, "CorelExplorer", "CorelExplorer.dll");
                if (File.Exists(candidate))
                {
                    return Assembly.LoadFrom(candidate);
                }
            }
            return null;
        }

        private static void RunSmoke()
        {
            // Ensure WPF Application context exists for ResourceDictionary / Dispatcher
            if (Application.Current == null)
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            }
            CorelExplorer.DockerUI.RunSmokeTest();
        }

        private static int RunInteractivePreview()
        {
            Application app = new Application();
            CorelExplorer.DockerUI docker = new CorelExplorer.DockerUI();

            Window window = new Window
            {
                Title = "CorelExplorer — Preview Standalone (CorelDRAW Docker)",
                Width = 1120,
                Height = 720,
                MinWidth = 420,
                MinHeight = 460,
                Background = new SolidColorBrush(Color.FromRgb(24, 24, 27)),
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = docker
            };
            window.Closed += (s, e) => docker.Shutdown();

            return app.Run(window);
        }
    }
}
