using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ScrollShot.Engine;
using ScrollShot.Themes;

namespace ScrollShot
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += delegate(object sender, UnobservedTaskExceptionEventArgs args)
            {
                LogException("UnobservedTaskException", args.Exception);
                args.SetObserved();
            };

            try
            {
                base.OnStartup(e);
                CaptureSettings settings = CaptureSettings.Load();
                ThemeManager.Apply(settings.ThemeName);
            }
            catch (Exception ex)
            {
                LogException("Startup", ex);
                MessageBox.Show(
                    "ScrollShot failed to start:\n" + ex.Message,
                    "ScrollShot Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown(1);
            }
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogException("Dispatcher", e.Exception);
            MessageBox.Show(
                "Unexpected error:\n" + e.Exception.Message,
                "ScrollShot Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            e.Handled = true;
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            if (ex != null)
                LogException("AppDomain", ex);
        }

        private static void LogException(string context, Exception ex)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ScrollShot");
                Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "crash.log");
                File.AppendAllText(logPath, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}\n\n", DateTime.Now, context, ex));
            }
            catch
            {
            }
        }
    }
}
