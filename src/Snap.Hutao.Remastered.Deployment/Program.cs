using Avalonia;
using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Snap.Hutao.Remastered.Deployment
{
    internal sealed class Program
    {
        public static string[] StartupArgs { get; private set; } = Array.Empty<string>();

        // Initialization code. Don't use any Avalonia, third-party APIs or any
        // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
        // yet and stuff might break.
        [STAThread]
        public static void Main(string[] args)
        {
            StartupArgs = args;
            InstallerText.Culture = SelectLanguage(args);
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }

        // A multilingual Windows installation can have a different system and user UI language.
        // Keep all messages in the chosen language, including those from asynchronous continuations.
        private static CultureInfo SelectLanguage(string[] args)
        {
            foreach (string arg in args)
            {
                if (arg is "--language=en-US" or "--language=zh-CN" or "--language=zh-TW")
                {
                    return CultureInfo.GetCultureInfo(arg["--language=".Length..]);
                }
            }

            const uint languageName = 0x08;
            uint length = 0;
            if (OperatingSystem.IsWindows()
                && GetUserPreferredUILanguages(languageName, out _, null, ref length)
                && length is > 1 and <= 32768)
            {
                char[] names = new char[length];
                if (GetUserPreferredUILanguages(languageName, out _, names, ref length))
                {
                    int end = Array.IndexOf(names, '\0');
                    if (end > 0)
                    {
                        try
                        {
                            return CultureInfo.GetCultureInfo(new string(names, 0, end));
                        }
                        catch (CultureNotFoundException)
                        {
                            // A custom Windows language can be unavailable in the installed runtime.
                        }
                    }
                }
            }

            return CultureInfo.CurrentUICulture;
        }

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetUserPreferredUILanguages(uint flags, out uint count, [Out] char[]? names, ref uint length);

        // Avalonia configuration, don't remove; also used by visual designer.
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
    }
}
