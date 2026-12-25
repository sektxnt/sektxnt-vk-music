// C# / WinForms / .NET 10 (net10.0-windows) — entry point of patched sektxnt music (WebView2 shell over vk.com/audio).
namespace VkMusicPortable;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
